using System;

namespace WorldBoxFortificationInterop
{
    // Opt-in fixture wiring. The lease must come from the existing Companion
    // session (owned process and world epoch); never from a player save name.
    public sealed class OwnedFixtureAuthority
    {
        private readonly Func<object> getOwnedEpoch;
        private readonly object epoch;
        private readonly PlacementAuthority placement;
        private readonly NativeObservation observation;
        private readonly NativeFrontiersRegistry frontiers;
        private readonly System.Collections.Generic.HashSet<long> authorized = new System.Collections.Generic.HashSet<long>();
        private City measuringCity;
        private Provider measuringProvider;
        private readonly System.Collections.Generic.Dictionary<long,SiegeWallClaim> siegeClaims =
            new System.Collections.Generic.Dictionary<long,SiegeWallClaim>();

        public OwnedFixtureAuthority(Func<object> getOwnedEpoch, NativeObservation observation,
            NativeFrontiersRegistry frontiers)
        {
            this.getOwnedEpoch = getOwnedEpoch ?? throw new ArgumentNullException(nameof(getOwnedEpoch));
            epoch = getOwnedEpoch() ?? throw new InvalidOperationException("No active owned fixture epoch");
            this.observation = observation ?? throw new ArgumentNullException(nameof(observation));
            this.frontiers = frontiers ?? throw new ArgumentNullException(nameof(frontiers));
            placement = new PlacementAuthority(epoch);
        }

        private bool TryTile(WorldTile tile, out long key)
        {
            key = -1;
            if (!ReferenceEquals(epoch, getOwnedEpoch())) return false;
            var map = World.world;
            if (tile == null || map == null || tile.x < 0 || tile.y < 0 ||
                tile.x >= MapBox.width || tile.y >= MapBox.height ||
                !ReferenceEquals(map.GetTile(tile.x, tile.y), tile))
                return false;
            // Independent from Unity's hashing and scoped to the verified epoch.
            key = ((long)tile.y << 32) | (uint)tile.x;
            return true;
        }

        public bool AttestExistingFrontiers(WorldTile tile, City originalCity)
        {
            if (!TryTile(tile, out long key) || originalCity == null || !originalCity.isAlive() ||
                tile.zone == null || !ReferenceEquals(tile.zone.city, originalCity) ||
                frontiers.ObserveOwner(tile) != Provider.Frontiers) return false;
            return placement.Attest(epoch, originalCity.getID(), key, Provider.Frontiers);
        }

        // Only call for a fixture-owned fresh perimeter with independently verified provenance.
        // The registry miss alone is explicitly insufficient.
        public bool AttestFresh(WorldTile tile, City city, Func<WorldTile, City, bool> freshWitness)
        {
            if (!TryTile(tile, out long key) || city == null || !city.isAlive() || freshWitness == null ||
                tile.zone == null || !ReferenceEquals(tile.zone.city, city) || tile.Type.wall ||
                frontiers.ObserveOwner(tile) != Provider.None || !freshWitness(tile, city)) return false;
            return placement.Attest(epoch, city.getID(), key, Provider.None);
        }

        private int Policy(City city)
        {
            switch (observation.Observe(city))
            {
                case Provider.Frontiers: return 2;
                case Provider.WallsAndSieges: return 3;
                default: return 0;
            }
        }

        public void BeginMeasuredPlacement(City city, Provider provider)
        {
            if (measuringCity != null || city == null || !ReferenceEquals(epoch, getOwnedEpoch()) ||
                (provider != Provider.Frontiers && provider != Provider.WallsAndSieges))
                throw new InvalidOperationException("An independent owned placement measurement is required");
            authorized.Clear();
            measuringCity = city;
            measuringProvider = provider;
        }

        public void EndMeasuredPlacement()
        {
            measuringCity = null;
            measuringProvider = Provider.None;
            authorized.Clear();
        }

        public bool DenyPlacement(WorldTile tile, City city, Provider provider)
        {
            if (!TryTile(tile, out long key) || city == null || !city.isAlive() ||
                tile.zone == null || !ReferenceEquals(tile.zone.city, city)) return true;
            var prior = frontiers.ObserveOwner(tile);
            if (provider != Provider.Frontiers && prior == Provider.Frontiers) return true;
            bool allowed = placement.AllowsPlacement(epoch, city.getID(), key, provider, Policy(city));
            if (allowed && ReferenceEquals(city, measuringCity) && measuringProvider == provider)
                authorized.Add(key);
            return !allowed;
        }

        // The fixture supplies a before/after witness from the same
        // synchronous invocation, never from a permission or a queue log.
        public bool RecordObservedPlacement(WorldTile tile, City city, Provider provider, bool observedTransition)
        {
            if (!observedTransition || !TryTile(tile, out long key) || city == null || !city.isAlive() ||
                !tile.Type.wall || !ReferenceEquals(city, measuringCity) ||
                measuringProvider != provider || !authorized.Contains(key))
                return false;

            // The terrain write may change current zone membership. The
            // native owner at authorization, not a later zone assignment,
            // is what this independently observed transition attests.
            var seen = frontiers.ObserveOwner(tile);
            if ((provider == Provider.Frontiers && seen != provider) ||
                (provider == Provider.WallsAndSieges && seen != Provider.None)) return false;

            bool confirmed = placement.ConfirmPlacement(epoch, city.getID(), key, provider, Policy(city));
            if (confirmed) {
                authorized.Remove(key);
                if (provider == Provider.WallsAndSieges)
                    siegeClaims[key] = new SiegeWallClaim(tile.x, tile.y, city.getID(), tile.top_type.id);
            }
            return confirmed;
        }

        // Exact physical readback, not just a remembered coordinate in a mod plan.
        private bool PresentClaim(SiegeWallClaim row)
        {
            var map = World.world;
            if (map == null || row == null || row.X < 0 || row.Y < 0 ||
                row.X >= MapBox.width || row.Y >= MapBox.height) return false;
            var tile = map.GetTile(row.X, row.Y);
            return TryTile(tile, out _) && tile.Type.wall && tile.top_type?.id == row.NativeTop &&
                frontiers.ObserveOwner(tile) == Provider.None;
        }

        public IDisposable OpenVerifiedSave(MapStats expected)
        {
            return NativeSiegeWallSave.OpenSerialization(expected,
                x => ReferenceEquals(x, epoch) && ReferenceEquals(getOwnedEpoch(), epoch),
                MapBox.width, MapBox.height,
                new System.Collections.Generic.List<SiegeWallClaim>(
                    System.Linq.Enumerable.Where(siegeClaims.Values, PresentClaim)));
        }

        public int RecoverVerifiedSave(MapStats loaded)
        {
            if (measuringCity != null || siegeClaims.Count != 0)
                throw new InvalidOperationException("Recover claims only into a fresh owned load");
            var rows = NativeSiegeWallSave.ReadLoaded(loaded,
                x => ReferenceEquals(x, epoch) && ReferenceEquals(getOwnedEpoch(), epoch),
                MapBox.width, MapBox.height, PresentClaim,
                row => frontiers.ObserveOwner(World.world.GetTile(row.X, row.Y)) == Provider.Frontiers);
            foreach (var row in rows)
            {
                var key = ((long)row.Y << 32) | (uint)row.X;
                if (!placement.Attest(epoch, row.OriginalCity, key, Provider.WallsAndSieges))
                    throw new InvalidOperationException("Recovered claim conflicts with opposite ownership");
                siegeClaims.Add(key, row);
            }
            return siegeClaims.Count;
        }

        internal bool AllowsFrontiersGateClose(City city, System.Collections.Generic.List<WorldTile> pending)
        {
            if (city == null || !city.isAlive() || pending == null ||
                !ReferenceEquals(epoch, getOwnedEpoch())) return false;

            // Read the full candidate set before native CloseTiles. No writes
            // or new attestations are made, even if the last slot is foreign.
            long id = city.getID();
            if (id <= 0 || pending.Count > 128) return false;
            int policy = Policy(city);
            var unique = new System.Collections.Generic.HashSet<long>();
            foreach (var tile in pending)
            {
                if (!TryTile(tile, out long key) || !unique.Add(key) || tile.Type.wall ||
                    !ReferenceEquals(tile.zone?.city, city) ||
                    !placement.AllowsPlacement(epoch, id, key, Provider.Frontiers, policy))
                    return false;
            }
            return true;
        }

        // For the isolated proof only: the fixture calls this after seeing
        // the same exact member in the successful native close list.
        internal bool ConfirmFrontiersGatePlacement(WorldTile tile, City city) =>
            city != null && city.isAlive() && TryTile(tile, out long key) &&
            tile.Type.wall && frontiers.ObserveOwner(tile) == Provider.Frontiers &&
            placement.ConfirmPlacement(epoch, city.getID(), key, Provider.Frontiers, Policy(city));

        internal bool AllowsFrontiersGateOpen(long originalCity, System.Collections.Generic.List<WorldTile> tiles)
        {
            if (tiles == null || originalCity <= 0 || !ReferenceEquals(epoch, getOwnedEpoch()))
                return false;
            var keys = new System.Collections.Generic.List<long>(tiles.Count);
            var owners = new System.Collections.Generic.Dictionary<long, Provider>(tiles.Count);
            foreach (var tile in tiles)
            {
                if (!TryTile(tile, out long key) || owners.ContainsKey(key) ||
                    !tile.Type.wall || frontiers.ObserveOwner(tile) != Provider.Frontiers)
                    return false;
                keys.Add(key);
                owners.Add(key, Provider.Frontiers);
            }
            return AtomicGateAuthority.CanOperate(keys, key => placement.DecideGateMutation(
                epoch, originalCity, key, Provider.Frontiers, owners[key]));
        }

        internal bool AllowsSiegeGateOpen(City city, System.Collections.Generic.List<WorldTile> tiles)
        {
            if (city == null || !city.isAlive() || tiles == null || tiles.Count > 128 ||
                !ReferenceEquals(epoch, getOwnedEpoch())) return false;
            var keys = new System.Collections.Generic.List<long>(tiles.Count);
            foreach (var tile in tiles)
            {
                if (!TryTile(tile, out long key) || !siegeClaims.TryGetValue(key, out var claim) ||
                    !PresentClaim(claim)) return false;
                keys.Add(key);
            }
            return AtomicGateAuthority.CanOperate(keys, key => placement.DecideGateMutation(
                epoch, city.getID(), key, Provider.WallsAndSieges, Provider.None));
        }

        public bool DenyCleanup(WorldTile tile, Provider provider) =>
            !TryTile(tile, out long key) || placement.DecideCleanup(epoch, key, provider,
                frontiers.ObserveOwner(tile)) != CleanupDecision.Allowed;
    }
}

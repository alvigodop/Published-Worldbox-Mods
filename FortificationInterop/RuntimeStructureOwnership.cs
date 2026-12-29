using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    internal enum WitnessedOwner { Unknown, Frontiers, WallsAndSieges, Conflicting }

    // Existing native witnesses are corroborated before mutation. In
    // particular, no wall graphic, current kingdom, or construction doctrine
    // alone gives any right to remove, damage, repair, or change it.
    internal sealed class RuntimeStructureOwnership
    {
        private readonly MapStats epoch;
        private readonly Func<MapStats> current;
        private readonly NativeFrontiersRegistry frontiers;
        private readonly PlacementAuthority sharedClaims;
        private readonly SiegeWallWorldClaims persisted;

        internal RuntimeStructureOwnership(MapStats exact,Func<MapStats> verified,
            NativeFrontiersRegistry front,PlacementAuthority existingClaims,SiegeWallWorldClaims corroboration)
        {
            epoch=exact ?? throw new ArgumentNullException(nameof(exact));
            current=verified ?? throw new ArgumentNullException(nameof(verified));
            frontiers=front ?? throw new ArgumentNullException(nameof(front));
            sharedClaims=existingClaims ?? throw new ArgumentNullException(nameof(existingClaims));
            persisted=corroboration ?? throw new ArgumentNullException(nameof(corroboration));
        }

        private bool TryKey(WorldTile tile,out long key)
        {
            key=-1;
            if(tile==null || !ReferenceEquals(epoch,current()) || World.world==null ||
                tile.x<0 || tile.y<0 || tile.x>=MapBox.width || tile.y>=MapBox.height ||
                !ReferenceEquals(World.world.GetTile(tile.x,tile.y),tile)) return false;
            key=((long)tile.y<<32)|(uint)tile.x;
            return true;
        }

        internal WitnessedOwner Read(WorldTile tile)
        {
            if(!TryKey(tile,out long key)) return WitnessedOwner.Unknown;
            var native=frontiers.ObserveOwner(tile);
            var walls=sharedClaims.DecideCleanup(epoch,key,Provider.WallsAndSieges,native);
            if(walls==CleanupDecision.ConflictingEvidence) return WitnessedOwner.Conflicting;
            if(walls==CleanupDecision.Allowed)
                return persisted.CorroboratesExisting(tile) ? WitnessedOwner.WallsAndSieges : WitnessedOwner.Unknown;
            // Frontiers has its own native registry, including walls created
            // before this addon. Do not make those disappear for lack of our
            // duplicate provenance. Authored W&S structures still veto overlap.
            return native==Provider.Frontiers ? WitnessedOwner.Frontiers : WitnessedOwner.Unknown;
        }

        internal bool CanCloseFreshFrontiersGate(City city,WorldTile tile) =>
            city!=null && city.isAlive() && TryKey(tile,out var key) && ReferenceEquals(tile.zone?.city,city) &&
            !tile.Type.wall && frontiers.ObserveOwner(tile)==Provider.None &&
            sharedClaims.DecideCleanup(epoch,key,Provider.WallsAndSieges,Provider.None)==CleanupDecision.Unproven;

        internal bool TryPrepareSiegeGate(City city,WorldTile tile,int policy)
        {
            if(city==null || !city.isAlive() || !TryKey(tile,out var key) || !ReferenceEquals(tile.zone?.city,city) ||
               tile.Type.wall || tile.building!=null || frontiers.ObserveOwner(tile)!=Provider.None) return false;
            if(sharedClaims.DecideGateMutation(epoch,city.getID(),key,Provider.WallsAndSieges,Provider.None)==
                CleanupDecision.Allowed) return persisted.CanRecloseGate(city,tile);
            return policy==3 && sharedClaims.Attest(epoch,city.getID(),key,Provider.None) &&
                sharedClaims.AllowsPlacement(epoch,city.getID(),key,Provider.WallsAndSieges,policy);
        }

        internal bool ConfirmSiegeGateOpen(City city,WorldTile tile) =>
            TryKey(tile,out _) && persisted.ConfirmGateOpened(city,tile);

        internal bool ConfirmSiegeGate(City city,WorldTile tile)
        {
            if(city==null || !TryKey(tile,out var key) || !tile.Type.wall ||
               !ReferenceEquals(tile.top_type,TopTileLibrary.wall_iron) || frontiers.ObserveOwner(tile)!=Provider.None)
                return false;
            if(sharedClaims.DecideGateMutation(epoch,city.getID(),key,Provider.WallsAndSieges,Provider.None)!=CleanupDecision.Allowed &&
               !sharedClaims.ConfirmPlacement(epoch,city.getID(),key,Provider.WallsAndSieges,3)) return false;
            return persisted.RecordWitnessed(city,tile,tile.top_type.id);
        }

        internal bool CanUpgradeSiegeWall(City origin,WorldTile tile) =>
            origin!=null && TryKey(tile,out var key) && Read(tile)==WitnessedOwner.WallsAndSieges &&
            sharedClaims.DecideGateMutation(epoch,origin.getID(),key,Provider.WallsAndSieges,Provider.None)==CleanupDecision.Allowed;

        internal bool ConfirmSiegeWallUpgrade(City origin,WorldTile tile,TopTileType next) =>
            next!=null && TryKey(tile,out _) && tile.Type.wall && ReferenceEquals(tile.top_type,next) &&
            persisted.RecordWitnessed(origin,tile,next.id);

        internal bool ConfirmNativeWallsDecay(WorldTile tile) =>
            TryKey(tile,out _) && persisted.RetireRecoveredClaim(tile);

        // Call only on a complete target group resolved by the original
        // provider. No half-operation with filtered ownership or consumed HP.
        internal bool CanMaintainAll(Provider caller,IList<WorldTile> affected)
        {
            if(caller!=Provider.Frontiers && caller!=Provider.WallsAndSieges ||
                affected==null || affected.Count==0 || affected.Count>128) return false;
            var unique=new HashSet<long>();
            var expected = caller==Provider.Frontiers ? WitnessedOwner.Frontiers : WitnessedOwner.WallsAndSieges;
            foreach(var tile in affected)
                if(!TryKey(tile,out long key) || !unique.Add(key) || Read(tile)!=expected)
                    return false;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    // Main-thread scope around one original wall-planning callback. Works
    // with the existing ledger and takes one native reservation snapshot.
    // The loader/patch installer must independently admit both exact mods
    // and supply the active native world epoch before using this adapter.
    internal sealed class RuntimePlacementBridge
    {
        private readonly Func<object> getEpoch;
        private readonly PlacementAuthority placement;
        private readonly NativeObservation policy;
        private readonly NativeFrontiersRegistry frontiers;
        private readonly NativeSiegeRegistry walls;
        private readonly GateReservations reservations;
        private Call current;
        private readonly Func<City,WorldTile,string,bool> persistSiegeWitness;
        internal bool NewConstructionOnHold { get; private set; }
        internal long FrontiersWrites { get; private set; }
        internal long SiegeWrites { get; private set; }
        internal long NoReservationSnapshot { get; private set; }

        private sealed class Call : IDisposable
        {
            internal readonly RuntimePlacementBridge Owner;
            internal readonly City City;
            internal readonly Provider Provider;
            internal readonly RuntimeWallWitness Witness;
            internal Call(RuntimePlacementBridge owner,City city,Provider provider,RuntimeWallWitness witness)
            { Owner=owner;City=city;Provider=provider;Witness=witness; }
            public void Dispose()
            {
                Witness.EndCall();
                if(ReferenceEquals(Owner.current,this)) Owner.current=null;
            }
        }

        internal RuntimePlacementBridge(Func<object> activeEpoch,PlacementAuthority existingPlacement,
            NativeObservation enacted,NativeFrontiersRegistry f,NativeSiegeRegistry s,GateReservations gates,
            Func<City,WorldTile,string,bool> recordConfirmedSiege = null)
        {
            getEpoch=activeEpoch ?? throw new ArgumentNullException(nameof(activeEpoch));
            placement=existingPlacement ?? throw new ArgumentNullException(nameof(existingPlacement));
            policy=enacted ?? throw new ArgumentNullException(nameof(enacted));
            frontiers=f ?? throw new ArgumentNullException(nameof(f));
            walls=s ?? throw new ArgumentNullException(nameof(s));
            reservations=gates ?? throw new ArgumentNullException(nameof(gates));
            persistSiegeWitness=recordConfirmedSiege;
        }

        // Call only at the exact native wall allocation boundary, not at a
        // whole city AI callback. No snapshot is taken for an unrelated call.
        internal IDisposable TryEnter(City city,Provider ownsAllocation)
        {
            if(NewConstructionOnHold || current!=null || city==null || !city.isAlive() ||
                (ownsAllocation!=Provider.Frontiers && ownsAllocation!=Provider.WallsAndSieges) ||
                getEpoch()==null)
                return null;
            if(!reservations.TrySnapshot(out HashSet<int> taken))
            {
                NoReservationSnapshot++;
                return null;
            }
            var witness=new RuntimeWallWitness(getEpoch,placement,policy,frontiers,walls,
                tile => tile==null ? (bool?)null : taken.Contains(tile.data.tile_id));
            var call=new Call(this,city,ownsAllocation,witness);
            current=call;
            return call;
        }

        internal bool DenyNewWall(WorldTile tile,City city,Provider provider)
        {
            var call=current;
            return NewConstructionOnHold || call==null || !ReferenceEquals(call.City,city) || call.Provider!=provider ||
                !call.Witness.TryBeginNewWall(city,tile,provider);
        }

        // A provider reports the exact output of the native paint and its
        // native registry. Never attest from an attempted operation alone.
        internal bool ObserveNativeCommit(WorldTile tile,City city,TopTileType expected,Provider provider)
        {
            var call=current;
            if(call==null || !ReferenceEquals(call.City,city) || call.Provider!=provider) return false;
            bool proved = expected!=null && call.Witness.TryCommitNewWall(city,tile,provider,expected.id);
            if(proved && provider==Provider.WallsAndSieges && persistSiegeWitness!=null)
                proved=persistSiegeWitness(city,tile,expected.id);
            // Return normally so native resource/cleanup bookkeeping finishes
            // for the write that already ran; fence future wall grants.
            if(!proved) NewConstructionOnHold=true;
            else if(provider==Provider.Frontiers) FrontiersWrites++;
            else if(provider==Provider.WallsAndSieges) SiegeWrites++;
            return proved;
        }
    }
}

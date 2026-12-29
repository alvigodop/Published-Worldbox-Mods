using System;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // One admitted native loaded map, one original-owner ledger, one paid
    // placement runtime. The existing loader remains responsible for selecting
    // an exact map/session; these boundaries never admit files or worlds by name.
    internal sealed class RuntimeFortificationSession : IDisposable
    {
        private readonly MapStats epoch;
        private readonly Func<MapStats> verifiedWorld;
        private readonly SiegeWallWorldClaims claims;
        private readonly RuntimePlacementBridge bridge;
        private RuntimePaidWallHooks paid;
        private RuntimeCleanupHooks cleanup;
        private RuntimeSiegeBlastHook blast;
        private RuntimeGateHooks gates;
        private RuntimeSiegeGateWrites gateWrites;
        private RuntimeSiegeDamageHook damage;
        private RuntimeSiegeUpgradeHook upgrade;
        private IDisposable pendingSave;
        internal int RestoredClaims { get; private set; }

        internal RuntimeFortificationSession(Assembly f,Assembly s,Assembly diplomacy,
            string admittedFrontiersPath,Func<Assembly,bool> admittedMods,Func<MapStats> exactLoadedMap,
            Func<MapStats,bool> nativeRegistriesReady, bool observedPilotMaintenance = false, bool gatePilot = false)
        {
            verifiedWorld=exactLoadedMap ?? throw new ArgumentNullException(nameof(exactLoadedMap));
            epoch=verifiedWorld() ?? throw new InvalidOperationException("World admission is not ready.");
            if(admittedMods==null || nativeRegistriesReady==null || !admittedMods(f) || !admittedMods(s) ||
                !admittedMods(diplomacy) || !nativeRegistriesReady(epoch))
                throw new InvalidOperationException("Exact mod and completed native load admission are required.");
            var owner=new PlacementAuthority(epoch);
            var frontiers=new NativeFrontiersRegistry(f,admittedFrontiersPath);
            claims=new SiegeWallWorldClaims(OwnedMap,frontiers,owner);
            RestoredClaims=claims.RestoreVerifiedNativeClaims(epoch);
            var nativePolicy=new NativeObservation(diplomacy);
            var reservations=new GateReservations(f,s);
            bridge=new RuntimePlacementBridge(()=>OwnedMap(),owner,nativePolicy,
                frontiers,new NativeSiegeRegistry(s),reservations,claims.RecordWitnessed);
            try
            {
                paid=RuntimePaidWallHooks.Attach(f,s,bridge,admittedMods,()=>OwnedMap()!=null);
                if(observedPilotMaintenance)
                {
                    var physical=new RuntimeStructureOwnership(epoch,OwnedMap,frontiers,owner,claims);
                    cleanup=new RuntimeCleanupHooks(f,s,physical,admittedMods);
                    blast=new RuntimeSiegeBlastHook(s,physical,admittedMods);
                    if(gatePilot)
                    {
                        gates=new RuntimeGateHooks(f,s,physical,reservations,nativePolicy,()=>OwnedMap()!=null);
                        gateWrites=new RuntimeSiegeGateWrites(s,physical,reservations,nativePolicy);
                        damage=new RuntimeSiegeDamageHook(s,physical);
                        upgrade=new RuntimeSiegeUpgradeHook(s,physical);
                    }
                }
            }
            catch { Dispose(); throw; }
        }

        private MapStats OwnedMap() =>
            World.world!=null && ReferenceEquals(verifiedWorld(),epoch) &&
                ReferenceEquals(World.world.map_stats,epoch) ? epoch : null;

        // Outer native serialization supplies the exact MapStats it is saving.
        // Its corresponding native finalizer must call EndSave, even on failure.
        internal bool BeginSave(MapStats nativeStats)
        {
            if(nativeStats==null || paid==null || pendingSave!=null || !ReferenceEquals(OwnedMap(),nativeStats)) return false;
            pendingSave=claims.EnterVerifiedNativeSerialization(nativeStats);
            return true;
        }

        internal void EndSave()
        {
            var scope=pendingSave;
            pendingSave=null;
            scope?.Dispose();
        }

        internal bool Hold => bridge.NewConstructionOnHold || gateWrites?.Faulted==true || upgrade?.Faulted==true;
        internal object PilotReadback => new
        {
            frontiers_writes=bridge.FrontiersWrites,
            walls_and_sieges_writes=bridge.SiegeWrites,
            unavailable_reservations=bridge.NoReservationSnapshot,
            hold=Hold
        };

        public void Dispose()
        {
            EndSave();
            upgrade?.Dispose();
            upgrade=null;
            damage?.Dispose();
            damage=null;
            gateWrites?.Dispose();
            gateWrites=null;
            gates?.Dispose();
            gates=null;
            blast?.Dispose();
            blast=null;
            cleanup?.Dispose();
            cleanup=null;
            var original=paid;
            paid=null;
            original?.Dispose();
        }
    }
}

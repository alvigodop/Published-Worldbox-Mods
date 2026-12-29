using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Native actions with whole-group bookkeeping must be authorized before
    // calling the original. Never run the controlled fixture's alternate hooks.
    internal sealed class RuntimeGateHooks : IDisposable
    {
        private const string Id="drift.worldbox.fortification.runtime.gates";
        private static RuntimeGateHooks active;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly List<MethodInfo> installed=new List<MethodInfo>();
        private readonly RuntimeStructureOwnership ownership;
        private readonly NativeFrontiersGatePlan frontPlan;
        private readonly NativeSiegeGateState siegePlan;
        private readonly GateReservations reservations;
        private readonly NativeObservation policy;
        private readonly Func<bool> owns;
        private readonly Type frontState;
        private readonly FieldInfo sieges, shut, breached, leaseUntil, siegeCities, siegeClosed;
        private readonly MethodInfo focus;

        internal RuntimeGateHooks(Assembly front,Assembly siege,RuntimeStructureOwnership owner,
            GateReservations nativeReservations,NativeObservation enacted,Func<bool> verified)
        {
            if(active!=null || owner==null || nativeReservations==null || enacted==null || verified==null)
                throw new InvalidOperationException("Exactly one admitted gate coordinator is required.");
            ownership=owner; reservations=nativeReservations; policy=enacted; owns=verified;
            frontPlan=new NativeFrontiersGatePlan(front);
            siegePlan=new NativeSiegeGateState(siege);
            var fs=front.GetType("Frontiers.Walls+Sieges",true);
            frontState=front.GetType("Frontiers.Walls+Sieges+Siege",true);
            var sw=siege.GetType("HelloWorld.WallBuilder",true);
            var ss=siege.GetType("HelloWorld.CityState",true);
            sieges=ExactField(fs,"_sieges",typeof(Dictionary<,>).MakeGenericType(typeof(long),frontState),true);
            shut=ExactField(frontState,"Shut",typeof(bool));
            breached=ExactField(frontState,"Breached",typeof(bool));
            leaseUntil=ExactField(frontState,"LeaseUntil",typeof(double));
            siegeCities=ExactField(sw,"_states",typeof(Dictionary<,>).MakeGenericType(typeof(City),ss),true);
            siegeClosed=ExactField(ss,"gates_closed",typeof(bool));
            focus=Exact(sw,"FocusSide",typeof(bool),ss,typeof(WorldTile),typeof(int).MakeByRefType(),
                typeof(int).MakeByRefType(),typeof(WorldTile).MakeByRefType());
            var pairs=new[]
            {
                (Exact(fs,"OpenTiles",typeof(void),frontState),nameof(OpenFrontiers)),
                (Exact(fs,"CloseTiles",typeof(void),frontState,front.GetType("Frontiers.Walls+Plan",true),
                    typeof(bool),front.GetType("Frontiers.Keep+Ring",true)),nameof(CloseFrontiers)),
                (Exact(fs,"EndSiege",typeof(void),typeof(City),frontState,typeof(double)),nameof(EndFrontiers)),
                (Exact(fs,"Lease",typeof(bool),typeof(City),typeof(double)),nameof(LeaseFrontiers)),
                (Exact(sw,"GateDamage",typeof(void),typeof(City),typeof(WorldTile),typeof(float)),nameof(AllowSiegeGateDamage)),
                (Exact(sw,"BreakSide",typeof(void),typeof(City),ss,typeof(int),typeof(int),typeof(double),typeof(bool)),nameof(BreakSiegeSide))
            };
            foreach(var pair in pairs)
                if(Harmony.GetPatchInfo(pair.Item1)?.Owners.Count>0)
                    throw new InvalidOperationException("Unreviewed native gate hook already registered: "+pair.Item1.Name);
            active=this;
            try
            {
                foreach(var pair in pairs)
                {
                    installed.Add(pair.Item1);
                    var prefix=AccessTools.DeclaredMethod(typeof(RuntimeGateHooks),pair.Item2);
                    harmony.Patch(pair.Item1,prefix:new HarmonyMethod(prefix));
                    if(Harmony.GetPatchInfo(pair.Item1)?.Prefixes.Count(p=>p.owner==Id)!=1)
                        throw new InvalidOperationException("Native gate hook registration was not witnessed.");
                }
            }
            catch { Dispose();throw; }
        }

        private static MethodInfo Exact(Type t,string n,Type result,params Type[] args)
        {
            var m=AccessTools.DeclaredMethod(t,n,args);
            if(m==null || !m.IsStatic || m.ReturnType!=result || m.ContainsGenericParameters)
                throw new InvalidOperationException("Native gate signature drift: "+t.Name+"."+n);
            return m;
        }

        private static FieldInfo ExactField(Type t,string n,Type type,bool isStatic=false)
        {
            var f=AccessTools.DeclaredField(t,n);
            if(f==null || f.IsStatic!=isStatic || f.FieldType!=type)
                throw new InvalidOperationException("Native gate field drift: "+t.Name+"."+n);
            return f;
        }

        private bool Open(object state,City city)
        {
            if(!owns() || !AtomicGateAuthority.TryReadFrontiersClosed(state,frontState,out var id,out var tiles,true) ||
               (city!=null && city.getID()!=id)) return false;
            return tiles.Count==0 || ownership.CanMaintainAll(Provider.Frontiers,tiles);
        }

        private static bool OpenFrontiers(object __0) => active?.Open(__0,null)==true;
        private static bool EndFrontiers(City __0,object __1) => __0!=null && active?.Open(__1,__0)==true;

        private static bool LeaseFrontiers(City __0,double __1,ref bool __result)
        {
            var run=active;
            if(run!=null && run.owns() && __0!=null && !double.IsNaN(__1) && !double.IsInfinity(__1) &&
               run.sieges.GetValue(null) is IDictionary states)
            {
                var state=states[__0.getID()];
                if(state==null) return true;
                if(state.GetType()==run.frontState)
                {
                    // Nonmutating early returns still belong to the native method.
                    if(!(bool)run.shut.GetValue(state) || (bool)run.breached.GetValue(state) ||
                       __1<(double)run.leaseUntil.GetValue(state)) return true;
                    if(run.Open(state,__0)) return true;
                }
            }
            __result=false;
            return false;
        }

        private static bool CloseFrontiers(object __0,object __1,bool __2,object __3)
        {
            var run=active;
            if(run==null || !run.Open(__0,null) ||
               !AtomicGateAuthority.TryReadFrontiersClosed(__0,run.frontState,out var id,out _,true) ||
               !run.frontPlan.TryRead(__0,__1,__2,__3,out var pending)) return false;
            if(pending.Count==0) return true;
            var city=pending[0]?.zone?.city;
            if(city==null || city.getID()!=id ||
               !run.policy.TryReadEnactedPolicy(city,out int option) || option==3 ||
               !run.reservations.TrySiegeSnapshot(out var siegeReserved)) return false;
            return pending.All(tile=>tile!=null && !siegeReserved.Contains(tile.data.tile_id) &&
                run.ownership.CanCloseFreshFrontiersGate(city,tile));
        }

        private static bool AllowSiegeGateDamage(City __0,WorldTile __1,float __2)
        {
            var run=active;
            if(run==null || !run.owns() || float.IsNaN(__2) || float.IsInfinity(__2) ||
               !(run.siegeCities.GetValue(null) is IDictionary states)) return false;
            if(__0==null || __1==null || !states.Contains(__0)) return true; // Original no-op.
            var state=states[__0];
            if(state==null) return false;
            if(!(bool)run.siegeClosed.GetValue(state)) return true;
            // Exact original read-only side selector, before the native HP debit.
            var args=new object[]{state,__1,0,0,null};
            if(!(bool)run.focus.Invoke(null,args)) return true;
            return BreakSiegeSide(__0,state,(int)args[2],(int)args[3]);
        }

        private static bool BreakSiegeSide(City __0,object __1,int __2,int __3)
        {
            var run=active;
            if(run==null || !run.owns() || __0==null ||
               !run.siegePlan.TryReadBreakSide(__1,__2,__3,out var tiles)) return false;
            return tiles.Count!=0 && run.ownership.CanMaintainAll(Provider.WallsAndSieges,tiles);
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            foreach(var target in installed) harmony.Unpatch(target,HarmonyPatchType.Prefix,Id);
            installed.Clear(); active=null;
        }
    }
}


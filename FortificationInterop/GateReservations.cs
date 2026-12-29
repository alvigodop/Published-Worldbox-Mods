using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // Read existing native plans once per audited placement call. Unknown plans
    // do not make a tile available; this is not a second reservation store.
    internal sealed class GateReservations
    {
        private readonly FieldInfo frontPlans, frontClosed, gates, prev, rings;
        private readonly FieldInfo siegeStates, siegeGates, siegeRings, siegeVersion, siegeTile;
        private readonly Type fPlan, sState, sGate;
        private const BindingFlags Access = BindingFlags.DeclaredOnly |
            BindingFlags.Public | BindingFlags.NonPublic;

        internal GateReservations(Assembly admittedFrontiers, Assembly admittedSiege)
        {
            var walls = admittedFrontiers.GetType("Frontiers.Walls",true);
            fPlan = admittedFrontiers.GetType("Frontiers.Walls+Plan",true);
            var nested = admittedFrontiers.GetType("Frontiers.Walls+Sieges",true);
            var builder = admittedSiege.GetType("HelloWorld.WallBuilder",true);
            sState = admittedSiege.GetType("HelloWorld.CityState",true);
            sGate = admittedSiege.GetType("HelloWorld.GateTile",true);
            var item = admittedSiege.GetType("HelloWorld.PlanItem",true);
            frontPlans = Bind(walls,"_plans",typeof(Dictionary<,>).MakeGenericType(typeof(long),fPlan),true);
            frontClosed = Bind(nested,"_shutIds",typeof(HashSet<int>),true);
            gates = Bind(fPlan,"Gates",typeof(HashSet<WorldTile>));
            prev = Bind(fPlan,"PrevGates",typeof(HashSet<WorldTile>));
            rings = Bind(fPlan,"RingGates",typeof(HashSet<WorldTile>));
            siegeStates = Bind(builder,"_states",typeof(Dictionary<,>).MakeGenericType(typeof(City),sState),true);
            siegeGates = Bind(sState,"gates",typeof(List<>).MakeGenericType(sGate));
            siegeRings = Bind(sState,"rings",typeof(List<>).MakeGenericType(typeof(List<>).MakeGenericType(item)));
            siegeVersion = Bind(sState,"gates_rings",typeof(int));
            siegeTile = Bind(sGate,"tile",typeof(WorldTile));
        }

        private static FieldInfo Bind(Type t,string name,Type contract,bool isStatic = false)
        {
            var f=t.GetField(name,Access | (isStatic ? BindingFlags.Static : BindingFlags.Instance));
            if(f == null || f.FieldType != contract)
                throw new InvalidOperationException("Native gate reservation contract drift: " + name);
            return f;
        }

        private static bool Add(HashSet<int> sink, FieldInfo field, object parent)
        {
            if(!(field.GetValue(parent) is HashSet<WorldTile> source) || source.Count > 8192)
                return false;
            foreach(var tile in source)
            {
                if(tile == null) continue;
                sink.Add(tile.data.tile_id);
            }
            return true;
        }

        internal bool TrySnapshot(out HashSet<int> taken)
        {
            taken=null;
            if(!(frontPlans.GetValue(null) is IDictionary front) || front.Count > 4096 ||
                !(frontClosed.GetValue(null) is HashSet<int> shut) || shut.Count > 131072 ||
                !(siegeStates.GetValue(null) is IDictionary siege) || siege.Count > 4096) return false;
            var result = new HashSet<int>(shut);
            foreach(object p in front.Values)
                if (p?.GetType() != fPlan || !Add(result,gates,p) ||
                    !Add(result,prev,p) || !Add(result,rings,p)) return false;
            if(!ReadSiege(siege,result)) return false;
            if(result.Count > 131072) return false;
            taken=result;
            return true;
        }

        internal bool TryFrontiersSnapshot(out HashSet<int> taken)
        {
            taken=null;
            if(!(frontPlans.GetValue(null) is IDictionary front) || front.Count>4096 ||
               !(frontClosed.GetValue(null) is HashSet<int> shut) || shut.Count>131072) return false;
            var result=new HashSet<int>(shut);
            foreach(var p in front.Values)
                if(p?.GetType()!=fPlan || !Add(result,gates,p) || !Add(result,prev,p) || !Add(result,rings,p))
                    return false;
            if(result.Count>131072) return false;
            taken=result;
            return true;
        }

        internal bool TrySiegeSnapshot(out HashSet<int> taken)
        {
            taken=null;
            if(!(siegeStates.GetValue(null) is IDictionary states) || states.Count>4096) return false;
            var result=new HashSet<int>();
            if(!ReadSiege(states,result) || result.Count>131072) return false;
            taken=result;
            return true;
        }

        private bool ReadSiege(IDictionary siege,HashSet<int> result)
        {
            foreach(object state in siege.Values)
            {
                if(state?.GetType()!=sState || !(siegeGates.GetValue(state) is IList entries) ||
                    !(siegeRings.GetValue(state) is IList existingRings) ||
                    entries.Count > 8192 || (int)siegeVersion.GetValue(state) != existingRings.Count)
                    return false;
                foreach(var entry in entries)
                {
                    if(entry?.GetType()!=sGate || !(siegeTile.GetValue(entry) is WorldTile tile)) return false;
                    result.Add(tile.data.tile_id);
                }
            }
            return true;
        }
    }
}

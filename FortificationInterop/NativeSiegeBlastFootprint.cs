using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // One exact native BlastWalls call: enclose both footprint validation
    // and all eventual original-provider terrain changes in the same turn.
    // This does not resolve WallDamage (its center can be a different PlanItem).
    internal sealed class NativeSiegeBlastFootprint
    {
        private readonly FieldInfo states,planned,gates,ringList,gateVersion,gateTile;
        private readonly Type stateType,gateType;
        private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;

        internal NativeSiegeBlastFootprint(Assembly admittedWalls)
        {
            var caller=admittedWalls.GetType("HelloWorld.WallBuilder",true);
            stateType=admittedWalls.GetType("HelloWorld.CityState",true);
            gateType=admittedWalls.GetType("HelloWorld.GateTile",true);
            var item=admittedWalls.GetType("HelloWorld.PlanItem",true);
            states=Bind(caller,"_states",typeof(Dictionary<,>).MakeGenericType(typeof(City),stateType),true);
            planned=Bind(stateType,"plan_tiles",typeof(HashSet<WorldTile>));
            gates=Bind(stateType,"gates",typeof(List<>).MakeGenericType(gateType));
            ringList=Bind(stateType,"rings",typeof(List<>).MakeGenericType(typeof(List<>).MakeGenericType(item)));
            gateVersion=Bind(stateType,"gates_rings",typeof(int));
            gateTile=Bind(gateType,"tile",typeof(WorldTile));
        }

        private static FieldInfo Bind(Type owner,string name,Type expected,bool isStatic=false)
        {
            var f=owner.GetField(name,Flags|(isStatic ? BindingFlags.Static : BindingFlags.Instance));
            if(f==null || f.FieldType!=expected)
                throw new InvalidOperationException("Native blast footprint field drift: "+name);
            return f;
        }

        // Bounded normal gameplay footprint. Larger or inconsistent native
        // inputs need explicit review rather than a partial blast.
        internal bool TryRead(WorldTile center,int radius,out List<WorldTile> affected)
        {
            affected=null;
            var map=World.world;
            if(map==null || center==null || radius<0 || radius>8 ||
                center.x<0 || center.y<0 || center.x>=MapBox.width || center.y>=MapBox.height ||
                !ReferenceEquals(map.GetTile(center.x,center.y),center) ||
                !(states.GetValue(null) is IDictionary all) || all.Count>4096) return false;

            // Build the shared physical neighborhood once. The opened
            // native method can stop after a count; this is a complete safe
            // superset of anything the chosen outcome could write.
            var neighborhood=new List<WorldTile>();
            for(int dx=-radius;dx<=radius;dx++)
            for(int dy=-radius;dy<=radius;dy++)
            {
                if(dx*dx+dy*dy>radius*radius+1) continue;
                int x=center.x+dx,y=center.y+dy;
                if(x<0 || y<0 || x>=MapBox.width || y>=MapBox.height) continue;
                var tile=map.GetTile(x,y);
                if(tile!=null && tile.Type.wall) neighborhood.Add(tile);
            }

            var result=new HashSet<WorldTile>();
            foreach(object state in all.Values)
            {
                if(state?.GetType()!=stateType || !(planned.GetValue(state) is HashSet<WorldTile> plan))
                    return false;
                if(plan.Count==0 || neighborhood.Count==0) continue;
                var candidates=neighborhood.FindAll(plan.Contains);
                if(candidates.Count==0) continue;
                if(!(gates.GetValue(state) is IList entries) || entries.Count>128 ||
                    !(ringList.GetValue(state) is IList rings) || (int)gateVersion.GetValue(state)!=rings.Count)
                    return false;
                var excluded=new HashSet<WorldTile>();
                foreach(var entry in entries)
                {
                    if(entry?.GetType()!=gateType || !(gateTile.GetValue(entry) is WorldTile tile))
                        return false;
                    excluded.Add(tile);
                }
                foreach(var tile in candidates)
                    if(!excluded.Contains(tile)) result.Add(tile);
                if(result.Count>128) return false;
            }
            affected=new List<WorldTile>(result);
            return true;
        }
    }
}

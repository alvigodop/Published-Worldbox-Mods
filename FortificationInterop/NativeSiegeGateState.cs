using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // The original OpenAllGates callback also clears HP, breach and barricade
    // state. Do not permit those side effects unless there are no unverified
    // subordinate structures. This is a controlled fixture boundary, not an
    // assertion that full in-game W&S gate administration is qualified.
    internal sealed class NativeSiegeGateState
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.DeclaredOnly |
            BindingFlags.Public | BindingFlags.NonPublic;
        private readonly Type state, gate;
        private readonly FieldInfo gates, rings, gateVersion, gateTile, gateHp, wallHp, breaches, barricades, gateRing, gateSide, gateClosed;

        internal NativeSiegeGateState(Assembly admitted)
        {
            state = admitted.GetType("HelloWorld.CityState", true);
            gate = admitted.GetType("HelloWorld.GateTile", true);
            var item = admitted.GetType("HelloWorld.PlanItem", true);
            gates = Exact(state, "gates", typeof(List<>).MakeGenericType(gate));
            rings = Exact(state, "rings", typeof(List<>).MakeGenericType(typeof(List<>).MakeGenericType(item)));
            gateVersion = Exact(state, "gates_rings", typeof(int));
            gateTile = Exact(gate, "tile", typeof(WorldTile));
            gateRing = Exact(gate, "ring", typeof(int));
            gateSide = Exact(gate, "side", typeof(int));
            gateClosed = Exact(gate, "closed", typeof(bool));
            gateHp = Exact(state, "gate_hp", typeof(Dictionary<int, float>));
            wallHp = Exact(state, "wall_hp", typeof(Dictionary<long, float>));
            breaches = Exact(state, "breaches", typeof(List<WorldTile>));
            barricades = Exact(state, "barricades", typeof(Building[]));
        }

        private static FieldInfo Exact(Type owner, string name, Type expected)
        {
            var field = owner.GetField(name, Flags);
            if (field == null || field.FieldType != expected)
                throw new InvalidOperationException("Walls & Sieges gate field drift: " + name);
            return field;
        }

        internal bool TryReadBreakSide(object native,int ringIndex,int side,out List<WorldTile> tiles)
        {
            tiles=null;
            if(native?.GetType()!=state || !(gates.GetValue(native) is IList all) ||
               !(rings.GetValue(native) is IList live) || ringIndex<0 || ringIndex>=live.Count ||
               (int)gateVersion.GetValue(native)!=live.Count || side<0 || side>3 || all.Count>128) return false;
            var answer=new List<WorldTile>();
            var seen=new HashSet<int>();
            foreach(var entry in all)
            {
                if(entry?.GetType()!=gate || !(gateTile.GetValue(entry) is WorldTile tile) ||
                   !seen.Add(tile.data.tile_id)) return false;
                if((int)gateRing.GetValue(entry)==ringIndex && (int)gateSide.GetValue(entry)==side &&
                    (bool)gateClosed.GetValue(entry)) answer.Add(tile);
            }
            tiles=answer;
            return true;
        }

        internal bool TryReadUnencumberedOpening(object native, out List<WorldTile> tiles)
        {
            tiles = null;
            if (native?.GetType() != state ||
                !(gates.GetValue(native) is IList entries) ||
                !(rings.GetValue(native) is IList current) ||
                (int)gateVersion.GetValue(native) != current.Count ||
                entries.Count == 0 || entries.Count > 128 ||
                !(gateHp.GetValue(native) is IDictionary ghp) || ghp.Count != 0 ||
                !(wallHp.GetValue(native) is IDictionary whp) || whp.Count != 0 ||
                !(breaches.GetValue(native) is List<WorldTile> broken) || broken.Count != 0 ||
                !(barricades.GetValue(native) is Building[] cover) || cover.Length > 128)
                return false;
            foreach (var building in cover)
                if (building != null) return false;
            var seen = new HashSet<int>();
            var items = new List<WorldTile>(entries.Count);
            foreach (var entry in entries)
            {
                if (entry?.GetType() != gate || !(gateTile.GetValue(entry) is WorldTile tile) ||
                    !seen.Add(tile.data.tile_id)) return false;
                items.Add(tile);
            }
            tiles = items;
            return true;
        }
    }
}

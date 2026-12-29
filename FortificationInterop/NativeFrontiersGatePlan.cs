using System;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // Preview the real close sites on the game thread. This preview grants no
    // authority: pass every candidate to the original-city ownership fence.
    internal sealed class NativeFrontiersGatePlan
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.DeclaredOnly |
            BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Methods = BindingFlags.Static | BindingFlags.DeclaredOnly |
            BindingFlags.Public | BindingFlags.NonPublic;
        private readonly Type plan, ring, state;
        private readonly FieldInfo gates, port, ringGates, closedTiles, closedIds;
        private readonly MethodInfo keepGate;
        private readonly Func<WorldTile, bool, bool> canWall;
        private readonly Func<WorldTile, bool> hasPeople;

        internal NativeFrontiersGatePlan(Assembly exactAdmittedFrontiers)
        {
            if (exactAdmittedFrontiers?.ManifestModule.ModuleVersionId !=
                new Guid("7e5aacdd-4c1e-4891-a864-07e51d633d6d"))
                throw new InvalidOperationException("Frontiers native gate plan version drift.");
            var walls = exactAdmittedFrontiers.GetType("Frontiers.Walls", true);
            var keep = exactAdmittedFrontiers.GetType("Frontiers.Keep", true);
            plan = exactAdmittedFrontiers.GetType("Frontiers.Walls+Plan", true);
            ring = exactAdmittedFrontiers.GetType("Frontiers.Keep+Ring", true);
            state = exactAdmittedFrontiers.GetType("Frontiers.Walls+Sieges+Siege", true);
            gates = ExactField(plan, "Gates", typeof(HashSet<WorldTile>));
            port = ExactField(plan, "PortOpenings", typeof(List<WorldTile>));
            ringGates = ExactField(plan, "RingGates", typeof(HashSet<WorldTile>));
            closedTiles = ExactField(state, "Tiles", typeof(List<WorldTile>));
            closedIds = ExactField(state, "TileIds", typeof(HashSet<int>));
            keepGate = ExactMethod(keep, "IsGate", ring, typeof(int), typeof(int));
            canWall = (Func<WorldTile, bool, bool>)ExactMethod(walls, "CanWall", typeof(WorldTile), typeof(bool))
                .CreateDelegate(typeof(Func<WorldTile, bool, bool>));
            hasPeople = (Func<WorldTile, bool>)ExactMethod(walls, "HasPeople", typeof(WorldTile))
                .CreateDelegate(typeof(Func<WorldTile, bool>));
        }

        private static FieldInfo ExactField(Type owner, string name, Type type)
        {
            var f = owner.GetField(name, Fields);
            if (f == null || f.FieldType != type)
                throw new InvalidOperationException("Frontiers native field drift: " + name);
            return f;
        }

        private static MethodInfo ExactMethod(Type owner, string name, params Type[] args)
        {
            var m = owner.GetMethod(name, Methods, null, args, null);
            if (m == null || m.ReturnType != typeof(bool) || m.ContainsGenericParameters)
                throw new InvalidOperationException("Frontiers native predicate drift: " + name);
            return m;
        }

        internal bool TryRead(object siege, object nativePlan, bool core, object keepRing,
            out List<WorldTile> candidates)
        {
            candidates = null;
            if (siege?.GetType() != state || nativePlan?.GetType() != plan ||
                (keepRing != null && keepRing.GetType() != ring)) return false;
            if (!(gates.GetValue(nativePlan) is HashSet<WorldTile> all) || all.Count > 128 ||
                !(port.GetValue(nativePlan) is List<WorldTile> ports) ||
                !(ringGates.GetValue(nativePlan) is HashSet<WorldTile> outer) ||
                !(closedTiles.GetValue(siege) is List<WorldTile> closed) ||
                !(closedIds.GetValue(siege) is HashSet<int> ids) || ids.Count != closed.Count ||
                ids.Count > 128) return false;
            var seen = new HashSet<int>();
            foreach (var tile in closed)
                if (tile == null || !ids.Contains(tile.data.tile_id) || !seen.Add(tile.data.tile_id))
                    return false;
            var pending = new List<WorldTile>(all.Count);
            foreach (var tile in all)
            {
                if (tile == null || ids.Contains(tile.data.tile_id) || ports.Contains(tile) || tile.Type.wall)
                    continue;
                if (core ? outer.Contains(tile) :
                    (keepRing != null && !(bool)keepGate.Invoke(null, new object[] {keepRing, tile.x, tile.y})))
                    continue;
                if (!canWall(tile, true) || hasPeople(tile)) continue;
                if (!seen.Add(tile.data.tile_id)) return false;
                pending.Add(tile);
            }
            candidates = pending;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Scoped, opt-in registration for the owned clone only. It is never
    // registered by a mod entrypoint; a trusted current Rig lease must call it.
    public sealed class OwnedFortificationHooks : IDisposable
    {
        private const string PatchId = "drift.worldbox.fortification.owned-fixture";
        private static OwnedFortificationHooks active;
        private readonly Harmony harmony = new Harmony(PatchId);
        private readonly Func<bool> stillOwned;
        private readonly OwnedFixtureAuthority authority;
        private readonly HashSet<MethodBase> touched = new HashSet<MethodBase>();
        private readonly MethodInfo fVisit, fSweep, fFell, fIsWall, fRemove, sPlace, sDecay, sProtected, terraform;
        private readonly Type fGateState;
        private readonly MethodInfo fGateOpen, fGateClose, fEndSiege, fLease, sOpenGates;
        private readonly FieldInfo fSieges, fShut, fBreached, fLeaseUntil, fGateCityId;
        private readonly NativeFrontiersGatePlan fGatePlan;
        private readonly NativeSiegeGateState sGateState;
        private readonly Func<WorldTile, City, bool> insideOtherRing;
        private readonly Func<WorldTile, bool> protectedByLiving;

        private OwnedFortificationHooks(Assembly frontiers, Assembly siege,
            Func<bool> stillOwned, OwnedFixtureAuthority authority, bool testGateOpening)
        {
            this.stillOwned = stillOwned;
            this.authority = authority;
            var f = frontiers.GetType("Frontiers.Walls", true);
            var reg = frontiers.GetType("Frontiers.WallRegistry", true);
            var s = siege.GetType("HelloWorld.WallBuilder", true);

            fVisit = Exact(f, "Visit", typeof(void), typeof(City));
            fSweep = Exact(f, "SweepRuins", typeof(void));
            fFell = Exact(f, "Fell", typeof(bool), typeof(WorldTile), typeof(City));
            fIsWall = Exact(f, "IsWallType", typeof(bool), typeof(TopTileType));
            fRemove = Exact(reg, "Remove", typeof(void), typeof(WorldTile));
            var inside = Exact(s, "InsideOtherRing", typeof(bool), typeof(WorldTile), typeof(City));
            insideOtherRing = (Func<WorldTile, City, bool>)inside.CreateDelegate(typeof(Func<WorldTile, City, bool>));
            sProtected = Exact(s, "ProtectedByLiving", typeof(bool), typeof(WorldTile));
            protectedByLiving = (Func<WorldTile, bool>)sProtected.CreateDelegate(typeof(Func<WorldTile, bool>));
            sDecay = Exact(s, "DecayTick", typeof(void));
            sPlace = s.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly).Single(m => m.Name == "PlaceWalls");
            var p = sPlace.GetParameters();
            if (sPlace.ReturnType != typeof(void) || p.Length != 4 ||
                p[0].ParameterType != typeof(City) || p[1].ParameterType.Name != "CityState" ||
                p[2].ParameterType.Name != "WallStyle" || p[3].ParameterType != typeof(bool))
                throw new InvalidOperationException("Walls & Sieges placement signature drift");
            terraform = Exact(typeof(MapAction), "terraformTop", typeof(void),
                typeof(WorldTile), typeof(TopTileType), typeof(bool));

            if (testGateOpening)
            {
                var sieges = frontiers.GetType("Frontiers.Walls+Sieges", true);
                fGateState = frontiers.GetType("Frontiers.Walls+Sieges+Siege", true);
                fGateOpen = Exact(sieges, "OpenTiles", typeof(void), fGateState);
                fGateClose = Exact(sieges, "CloseTiles", typeof(void), fGateState,
                    frontiers.GetType("Frontiers.Walls+Plan", true), typeof(bool),
                    frontiers.GetType("Frontiers.Keep+Ring", true));
                fEndSiege = Exact(sieges, "EndSiege", typeof(void), typeof(City), fGateState, typeof(double));
                fLease = Exact(sieges, "Lease", typeof(bool), typeof(City), typeof(double));
                fGatePlan = new NativeFrontiersGatePlan(frontiers);
                fSieges = AccessTools.DeclaredField(sieges, "_sieges");
                if (fSieges == null || !fSieges.IsStatic ||
                    fSieges.FieldType != typeof(Dictionary<,>).MakeGenericType(typeof(long), fGateState))
                    throw new InvalidOperationException("Frontiers siege dictionary contract drift");
                fGateCityId = SiegeField("CityId", typeof(long));
                fShut = SiegeField("Shut", typeof(bool));
                fBreached = SiegeField("Breached", typeof(bool));
                fLeaseUntil = SiegeField("LeaseUntil", typeof(double));
                sGateState = new NativeSiegeGateState(siege);
                sOpenGates = Exact(s, "OpenAllGates", typeof(void), typeof(City),
                    siege.GetType("HelloWorld.CityState", true));
                foreach (var target in new[] { fGateOpen, fGateClose, fEndSiege, fLease, sOpenGates })
                    if (Harmony.GetPatchInfo(target) != null)
                        throw new InvalidOperationException("Unexpected pre-existing patch on " + target);
            }

            // Stop before registering anything if an exact member or method body differs.
            NativeWallsPlacement.Prepare(siege, Method("DenySiegePlacement"));
            FrontiersLoopGate.Prepare(Original(fVisit), fFell, Method("DenyFrontiersPlacement"));
            FrontiersCleanupGate.Prepare(Original(fSweep), fIsWall, fRemove, Method("DenyFrontiersCleanup"));
            WallsDecayGate.Prepare(Original(sDecay), sProtected, terraform, Method("DenySiegeCleanup"));

            foreach (var target in new[] { fVisit, fSweep, sPlace, sDecay })
                if (Harmony.GetPatchInfo(target) != null)
                    throw new InvalidOperationException("Unexpected pre-existing patch on " + target);
        }

        public static OwnedFortificationHooks Install(Assembly frontiers, Assembly siege,
            Func<Assembly, bool> admitted,
            Func<bool> stillOwned, OwnedFixtureAuthority authority, bool testGateOpening = false)
        {
            if (active != null || frontiers == null || siege == null || ReferenceEquals(frontiers, siege) ||
                authority == null || admitted == null || stillOwned == null || !stillOwned() ||
                !admitted(frontiers) || !admitted(siege))
                throw new InvalidOperationException("Exact versions and active owned fixture lease required");
            var run = new OwnedFortificationHooks(frontiers, siege, stillOwned, authority, testGateOpening);
            active = run;
            try
            {
                run.Attach(run.fVisit, "FrontiersPlacement");
                run.Attach(run.fSweep, "FrontiersCleanup");
                run.Attach(run.sPlace, "SiegePlacement");
                run.Attach(run.sDecay, "SiegeCleanup");
                if (run.fGateOpen != null)
                {
                    run.AttachPrefix(run.fGateOpen, "AllowFrontiersGateOpen");
                    run.AttachPrefix(run.fGateClose, "AllowFrontiersGateClose");
                    run.AttachPrefix(run.fEndSiege, "AllowFrontiersEndSiege");
                    run.AttachPrefix(run.fLease, "AllowFrontiersLease");
                    run.AttachPrefix(run.sOpenGates, "AllowSiegeOpenGates");
                }
                if (!stillOwned()) throw new InvalidOperationException("Fixture changed during hook registration");
                return run;
            }
            catch
            {
                run.Dispose();
                throw;
            }
        }

        private void Attach(MethodInfo target, string hook)
        {
            if (!stillOwned()) throw new InvalidOperationException("Owned fixture lease was lost");
            touched.Add(target);
            harmony.Patch(target, transpiler: new HarmonyMethod(Method(hook)));
            var info = Harmony.GetPatchInfo(target);
            if (info == null || info.Transpilers.Count(t => t.owner == PatchId) != 1)
                throw new InvalidOperationException("Transpiler registration was not witnessed");
        }

        private void AttachPrefix(MethodInfo target, string hook)
        {
            if (!stillOwned()) throw new InvalidOperationException("Owned fixture lease was lost");
            touched.Add(target);
            harmony.Patch(target, prefix: new HarmonyMethod(Method(hook)));
            var info = Harmony.GetPatchInfo(target);
            if (info == null || info.Prefixes.Count(t => t.owner == PatchId) != 1)
                throw new InvalidOperationException("Gate prefix registration was not witnessed");
        }

        private FieldInfo SiegeField(string name, Type expected)
        {
            var field = AccessTools.DeclaredField(fGateState, name);
            if (field == null || field.IsStatic || field.FieldType != expected)
                throw new InvalidOperationException("Frontiers native siege field drift: " + name);
            return field;
        }

        private bool CanOpen(object state, City callerCity)
        {
            if (!stillOwned() ||
                !AtomicGateAuthority.TryReadFrontiersClosed(state, fGateState, out long cityId,
                    out var tiles, allowEmpty: true) ||
                (callerCity != null && callerCity.getID() != cityId)) return false;
            // A corroborated empty set changes no tiles, so allow the native
            // caller to retire an already open siege as usual.
            return tiles.Count == 0 || authority.AllowsFrontiersGateOpen(cityId, tiles);
        }

        private static bool AllowFrontiersGateOpen(object __0) =>
            active != null && active.CanOpen(__0, null);

        private static bool AllowFrontiersEndSiege(City __0, object __1) =>
            active != null && __0 != null && active.CanOpen(__1, __0);

        private static bool AllowFrontiersGateClose(object __0, object __1, bool __2, object __3)
        {
            var run = active;
            if (run == null || !run.stillOwned() ||
                !AtomicGateAuthority.TryReadFrontiersClosed(__0, run.fGateState, out long cityId,
                    out var closed, allowEmpty: true) ||
                (closed.Count != 0 && !run.authority.AllowsFrontiersGateOpen(cityId, closed)) ||
                !run.fGatePlan.TryRead(__0, __1, __2, __3, out var pending))
                return false;
            if (pending.Count == 0) return true; // Native plan cannot produce a write.
            var city = pending[0].zone?.city;
            return city != null && city.getID() == cityId && run.authority.AllowsFrontiersGateClose(city, pending);
        }

        private static bool AllowFrontiersLease(City __0, double __1, ref bool __result)
        {
            var run = active;
            if (run != null && run.stillOwned() && !double.IsNaN(__1) &&
                !double.IsInfinity(__1) && run.fSieges.GetValue(null) is System.Collections.IDictionary sieges)
            {
                if (__0 == null || !sieges.Contains(__0.getID())) return true;
                var state = sieges[__0.getID()];
                if (state?.GetType() == run.fGateState)
                {
                    var until = (double)run.fLeaseUntil.GetValue(state);
                    if (!(bool)run.fShut.GetValue(state) || (bool)run.fBreached.GetValue(state) ||
                        (!double.IsNaN(until) && __1 < until) || run.CanOpen(state, __0)) return true;
                }
            }
            __result = false;
            return false;
        }

        private static bool AllowSiegeOpenGates(City __0, object __1) =>
            active != null && active.stillOwned() &&
            active.sGateState.TryReadUnencumberedOpening(__1, out var tiles) &&
            active.authority.AllowsSiegeGateOpen(__0, tiles);

        public void Dispose()
        {
            if (!ReferenceEquals(active, this)) return;
            // Only remove our exact hooks, never another component's Harmony owner.
            foreach (var method in touched)
                harmony.Unpatch(method, (method == fGateOpen || method == fGateClose || method == fEndSiege || method == fLease || method == sOpenGates)
                    ? HarmonyPatchType.Prefix : HarmonyPatchType.Transpiler,
                    PatchId);
            touched.Clear();
            active = null;
        }

        private static MethodInfo Exact(Type owner, string name, Type result, params Type[] args)
        {
            var m = AccessTools.DeclaredMethod(owner, name, args);
            if (m == null || !m.IsStatic || m.ReturnType != result || m.ContainsGenericParameters)
                throw new InvalidOperationException("Exact method contract drift: " + owner.FullName + "." + name);
            return m;
        }

        private static MethodInfo Method(string name) =>
            typeof(OwnedFortificationHooks).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        private static List<CodeInstruction> Original(MethodInfo m)
        {
            ILGenerator gen;
            return PatchProcessor.GetOriginalInstructions(m, out gen);
        }

        private static IEnumerable<CodeInstruction> FrontiersPlacement(IEnumerable<CodeInstruction> body) =>
            FrontiersLoopGate.Prepare(body.ToList(), active.fFell, Method("DenyFrontiersPlacement"));
        private static IEnumerable<CodeInstruction> FrontiersCleanup(IEnumerable<CodeInstruction> body) =>
            FrontiersCleanupGate.Prepare(body.ToList(), active.fIsWall, active.fRemove, Method("DenyFrontiersCleanup"));
        private static IEnumerable<CodeInstruction> SiegePlacement(IEnumerable<CodeInstruction> body) =>
            PlacementCallsite.Rewrite(body, active.insideOtherRing.Method, Method("DenySiegePlacement"));
        private static IEnumerable<CodeInstruction> SiegeCleanup(IEnumerable<CodeInstruction> body) =>
            WallsDecayGate.Prepare(body.ToList(), active.sProtected, active.terraform, Method("DenySiegeCleanup"));

        private static bool DenyFrontiersPlacement(WorldTile tile, City city) =>
            active == null || !active.stillOwned() || active.authority.DenyPlacement(tile, city, Provider.Frontiers);
        private static bool DenyFrontiersCleanup(WorldTile tile) =>
            active == null || !active.stillOwned() || active.authority.DenyCleanup(tile, Provider.Frontiers);
        private static bool DenySiegePlacement(WorldTile tile, City city) =>
            active == null || !active.stillOwned() || active.insideOtherRing(tile, city) ||
            active.authority.DenyPlacement(tile, city, Provider.WallsAndSieges);
        private static bool DenySiegeCleanup(WorldTile tile) =>
            active == null || !active.stillOwned() || active.protectedByLiving(tile) ||
            active.authority.DenyCleanup(tile, Provider.WallsAndSieges);
    }
}

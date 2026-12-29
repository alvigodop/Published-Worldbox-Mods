using System;
using System.Reflection;
using HarmonyLib;
using ai.behaviours;

namespace DivineDynasties.CivilianResponse
{
    // Independent observer of two native terrain changes, not a new job or XP ledger.
    internal static class NativeCivicWorkExperience
    {
        private static bool fieldHeld, roadHeld;
        private static int amount;

        private struct Work
        {
            internal MapBox World;
            internal MapStats Map;
            internal Actor Actor;
            internal ActorData ActorData;
            internal City City;
            internal CitizenJobAsset Job;
            internal WorldTile Tile;
            internal TopTileType Desired, Prior;
            internal long ActorId, CityId;
            internal int Level, Experience;
        }

        internal static string Bind(Harmony harmony)
        {
            var extraction = AccessTools.DeclaredMethod(typeof(BehExtractResourcesFromBuilding), "execute", new[] { typeof(Actor) });
            var info = extraction == null ? null : Harmony.GetPatchInfo(extraction);
            Assembly owner = null;
            if (info != null)
                foreach (var p in info.Postfixes)
                {
                    var patch = p.PatchMethod;
                    if (p.owner != "devin.civmind" || patch?.DeclaringType?.FullName != "CivMindOverhaul.PatchProductiveExtraction") continue;
                    if (owner != null) return "ambiguous productive XP owner; keeping stock";
                    owner = patch.DeclaringType.Assembly;
                }

            var setting = owner?.GetType("CivMindOverhaul.Cfg", false)?.GetField("JobXpAmount",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            if (setting?.FieldType != typeof(int))
                return "existing productive XP setting not found; keeping stock";

            try { amount = (int)setting.GetValue(null); }
            catch (Exception e) { return "productive XP setting unavailable; keeping stock: " + e.GetType().Name; }
            if (amount <= 0) return "productive XP disabled in Civ Mind; keeping stock";

            bool field = BindAction(harmony, typeof(BehMakeFarm), nameof(BeforeField), nameof(AfterField));
            bool road = BindAction(harmony, typeof(BehCityActorCreateRoad), nameof(BeforeRoad), nameof(AfterRoad));
            return "field=" + (field ? "active" : "stock") + ", road=" + (road ? "active" : "stock");
        }

        private static bool BindAction(Harmony harmony, Type type, string before, string after)
        {
            var method = AccessTools.DeclaredMethod(type, "execute", new[] { typeof(Actor) });
            if (method == null || method.IsStatic || method.ReturnType != typeof(BehResult))
                return false;
            var existing = Harmony.GetPatchInfo(method);
            bool frontiersRoad = type == typeof(BehCityActorCreateRoad) && IsReviewedFrontiersRoadGuard(existing);
            if (existing?.Owners.Count > 0 && !frontiersRoad)
                return false;

            try
            {
                var prefix = new HarmonyMethod(typeof(NativeCivicWorkExperience), before) { priority = Priority.Last };
                if (frontiersRoad) prefix.after = new[] { "midnight.frontiers" };
                harmony.Patch(method, prefix: prefix,
                    postfix: new HarmonyMethod(typeof(NativeCivicWorkExperience), after) { priority = Priority.Last });
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CivilianResponse] Civic work XP could not observe " +
                    type.Name + ": " + e.GetType().Name);
                return false;
            }
        }

        // Keep the shipped Frontiers wall guard in charge. Any unknown/replaced
        // owner, additional hook, or updated binary must be reviewed separately.
        private static bool IsReviewedFrontiersRoadGuard(Patches patches)
        {
            if (patches == null || patches.Prefixes.Count != 1 || patches.Postfixes.Count != 0 ||
                patches.Transpilers.Count != 0 || patches.Finalizers.Count != 0) return false;
            var prefix = patches.Prefixes[0];
            var method = prefix.PatchMethod;
            if (prefix.owner != "midnight.frontiers" || method?.DeclaringType?.FullName != "Frontiers.Walls" ||
                method.Name != "RoadTilePrefix" || !method.IsStatic || method.ReturnType != typeof(bool) ||
                method.Module.ModuleVersionId != new Guid("7e5aacdd-4c1e-4891-a864-07e51d633d6d")) return false;
            var parameters = method.GetParameters();
            return parameters.Length == 2 && parameters[0].ParameterType == typeof(Actor)
                && parameters[1].ParameterType == typeof(BehResult).MakeByRefType();
        }

        private static void BeforeField(Actor __0, out Work __state) =>
            __state = Capture(__0, CitizenJobLibrary.farmer, TopTileLibrary.field, ref fieldHeld);
        private static void BeforeRoad(Actor __0, out Work __state) =>
            __state = Capture(__0, CitizenJobLibrary.road_builder, TopTileLibrary.road, ref roadHeld);
        private static void AfterField(Actor __0, BehResult __result, bool __runOriginal, ref Work __state) =>
            Complete(__0, __result, __runOriginal, ref __state, ref fieldHeld);
        private static void AfterRoad(Actor __0, BehResult __result, bool __runOriginal, ref Work __state) =>
            Complete(__0, __result, __runOriginal, ref __state, ref roadHeld);

        private static Work Capture(Actor worker, CitizenJobAsset job, TopTileType desired, ref bool held)
        {
            if (held || amount <= 0 || job == null || desired == null ||
                !ReferenceEquals(worker?.citizen_job, job)) return default;
            try
            {
                var world = World.world;
                var city = worker.city;
                var tile = worker.beh_tile_target;
                if (world?.map_stats == null || !Eligible(worker) || city?.data == null ||
                    !city.isAlive() || tile == null || ReferenceEquals(tile.top_type, desired) ||
                    !ReferenceEquals(tile.zone?.city, city) ||
                    !ReferenceEquals(world.GetTile(tile.x, tile.y), tile)) return default;

                long actorId = worker.getID(), cityId = city.getID();
                if (actorId <= 0 || cityId <= 0 ||
                    !ReferenceEquals(world.units?.get(actorId), worker) ||
                    !ReferenceEquals(world.cities?.get(cityId), city)) return default;
                return new Work { World = world, Map = world.map_stats, Actor = worker, ActorData = worker.data,
                    City = city, CityId = cityId, ActorId = actorId, Job = job, Tile = tile, Desired = desired,
                    Prior = tile.top_type, Level = worker.data.level, Experience = worker.data.experience };
            }
            catch (Exception e) { Hold(ref held, e); return default; }
        }

        private static void Complete(Actor worker, BehResult result, bool ran, ref Work state, ref bool held)
        {
            var work = state;
            state = default;
            if (held || work.Actor == null || !ran || result != BehResult.Continue) return;
            try
            {
                var tile = work.Tile;
                var world = World.world;
                if (!ReferenceEquals(world, work.World) || !ReferenceEquals(world.map_stats, work.Map) ||
                    !ReferenceEquals(worker, work.Actor) || !Eligible(worker) ||
                    !ReferenceEquals(worker.data, work.ActorData) || !ReferenceEquals(worker.city, work.City) ||
                    !work.City.isAlive() || !ReferenceEquals(worker.citizen_job, work.Job) ||
                    !ReferenceEquals(worker.beh_tile_target, tile) || !ReferenceEquals(tile.zone?.city, work.City) ||
                    !ReferenceEquals(world.GetTile(tile.x, tile.y), tile) ||
                    !ReferenceEquals(world.units?.get(work.ActorId), worker) ||
                    !ReferenceEquals(world.cities?.get(work.CityId), work.City)) return;

                int xp = CivicWorkExperienceAward.AfterWork(amount, ReferenceEquals(work.Prior, work.Desired),
                    ReferenceEquals(tile.top_type, work.Desired), worker.data.level == work.Level &&
                    worker.data.experience == work.Experience);
                if (xp > 0) worker.addExperience(xp);
            }
            catch (Exception e) { Hold(ref held, e); }
        }

        private static bool Eligible(Actor worker) => worker?.data != null && worker.asset?.can_level_up == true &&
            worker.isAlive() && worker.isAdult() && worker.isKingdomCiv() &&
            worker.isProfession(UnitProfession.Unit) && !worker.isKing() && !worker.isCityLeader();

        private static void Hold(ref bool held, Exception error)
        {
            held = true;
            UnityEngine.Debug.LogWarning("[CivilianResponse] Civic work XP paused after " + error.GetType().Name);
        }
    }
}

using System;
using HarmonyLib;
using ai.behaviours;
using UnityEngine;

namespace DivineDynasties.ProductiveWorkXp
{
    // Optional builder completion XP observer. Neither schedules construction
    // nor changes native loot or wages.
    [HarmonyPatch(typeof(BehBuildTarget), nameof(BehBuildTarget.execute), new[] { typeof(Actor) })]
    internal static class PatchBuilderCompletionXp
    {
        private static bool held;

        private sealed class Attempt
        {
            internal MapStats Map;
            internal Actor Worker;
            internal ActorData WorkerData;
            internal City City;
            internal CitizenJobAsset Job;
            internal Building Target;
            internal BuildingData TargetData;
            internal long WorkerId, CityId, TargetId;
            internal int Level, Xp;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(Actor __0, out Attempt __state)
        {
            __state = null;
            if (held || !Main.BuilderCompletionXpEnabled || Main.JobXpAmount <= 0) return;
            try
            {
                var world = World.world;
                var a = __0;
                var city = a?.city;
                var b = a?.beh_building_target;
                if (world?.map_stats == null || a?.data == null || a.asset?.can_level_up != true ||
                    !a.isAlive() || !a.isKingdomCiv() || a.citizen_job?.id != "builder" ||
                    city == null || !city.isAlive() || b?.data == null || !b.isUnderConstruction() ||
                    !ReferenceEquals(city, b.getCity())) return;
                var ai = a.getID();
                var ci = city.getID();
                var bi = b.getID();
                if (ai <= 0 || ci <= 0 || bi <= 0 ||
                    !ReferenceEquals(world.units?.get(ai), a) ||
                    !ReferenceEquals(world.cities?.get(ci), city) ||
                    !ReferenceEquals(world.buildings?.get(bi), b)) return;
                __state = new Attempt
                {
                    Map = world.map_stats,
                    Worker = a,
                    WorkerData = a.data,
                    City = city,
                    Job = a.citizen_job,
                    Target = b,
                    TargetData = b.data,
                    WorkerId = ai,
                    CityId = ci,
                    TargetId = bi,
                    Level = a.data.level,
                    Xp = a.data.experience,
                };
            }
            catch (Exception e) { Hold(e); }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Actor __0, BehResult __result, bool __runOriginal, ref Attempt __state)
        {
            var mark = __state;
            __state = null;
            if (held || mark == null || !__runOriginal || __result != BehResult.Continue ||
                !Main.BuilderCompletionXpEnabled || Main.JobXpAmount <= 0) return;
            try
            {
                var world = World.world;
                var b = mark.Target;
                if (world == null || !ReferenceEquals(world.map_stats, mark.Map) ||
                    !ReferenceEquals(__0, mark.Worker) || !ReferenceEquals(__0.data, mark.WorkerData) ||
                    !__0.isAlive() || !__0.isKingdomCiv() || __0.asset?.can_level_up != true ||
                    !ReferenceEquals(__0.city, mark.City) || !mark.City.isAlive() ||
                    !ReferenceEquals(__0.citizen_job, mark.Job) || !ReferenceEquals(__0.beh_building_target, b) ||
                    !ReferenceEquals(b.data, mark.TargetData) || !ReferenceEquals(b.getCity(), mark.City) ||
                    !ReferenceEquals(world.units?.get(mark.WorkerId), __0) ||
                    !ReferenceEquals(world.cities?.get(mark.CityId), mark.City) ||
                    !ReferenceEquals(world.buildings?.get(mark.TargetId), b) ||
                    b.isUnderConstruction() || !b.isUsable() ||
                    __0.data.level != mark.Level || __0.data.experience != mark.Xp) return;
                __0.addExperience(Math.Min(20, Main.JobXpAmount));
            }
            catch (Exception e) { Hold(e); }
        }

        private static void Hold(Exception e)
        {
            if (held) return;
            held = true;
            Debug.LogWarning("[ProductiveWorkXp] Builder experience paused after " + e.GetType().Name);
        }
    }
}

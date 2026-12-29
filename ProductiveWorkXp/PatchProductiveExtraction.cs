using System;
using System.Collections.Generic;
using HarmonyLib;
using ai.behaviours;

namespace DivineDynasties.ProductiveWorkXp
{
    // Observe one productive native extraction action. Never rewards cancelled jobs
    // or storage withdrawals, and never replaces vanilla job scheduling.
    [HarmonyPatch(typeof(BehExtractResourcesFromBuilding), "execute")]
    internal static class PatchProductiveExtraction
    {
        private sealed class Witness
        {
            internal Actor Actor;
            internal ActorData Data;
            internal City City;
            internal CitizenJobAsset Job;
            internal Building Source;
            internal Dictionary<string, int> Before;
        }

        private static void Prefix(Actor pActor, out Witness __state)
        {
            __state = null;
            if (Main.JobXpAmount <= 0 || pActor == null || !pActor.isAlive() ||
                pActor.data == null || pActor.asset == null || !pActor.asset.can_level_up ||
                pActor.citizen_job == null || pActor.city == null || !pActor.city.isAlive())
                return;
            var source = pActor.beh_building_target;
            var outputs = source == null || source.asset == null ? null : source.asset.resources_given;
            if (outputs == null || outputs.Count == 0)
                return;

            var inventory = pActor.inventory;
            var items = inventory == null ? null : ActorBagExtensions.getResources(inventory);
            var before = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var expected in outputs)
            {
                if (expected.amount <= 0 || string.IsNullOrEmpty(expected.id))
                    continue;
                before[expected.id] = Amount(items, expected.id);
            }
            if (before.Count != 0)
            {
                __state = new Witness
                {
                    Actor = pActor,
                    Data = pActor.data,
                    City = pActor.city,
                    Job = pActor.citizen_job,
                    Source = source,
                    Before = before,
                };
            }
        }

        private static void Postfix(Actor pActor, BehResult __result, ref Witness __state, bool __runOriginal)
        {
            var witness = __state;
            __state = null;
            if (!__runOriginal || __result != BehResult.Continue || Main.JobXpAmount <= 0 ||
                witness == null || !ReferenceEquals(pActor, witness.Actor) || !pActor.isAlive() ||
                !ReferenceEquals(pActor.data, witness.Data) || !ReferenceEquals(pActor.city, witness.City) ||
                !witness.City.isAlive() || !ReferenceEquals(pActor.citizen_job, witness.Job) ||
                !ReferenceEquals(pActor.beh_building_target, witness.Source))
                return;
            var inventory = pActor.inventory;
            if (inventory == null)
                return;
            var items = ActorBagExtensions.getResources(inventory);
            if (items == null)
                return;
            foreach (var pair in witness.Before)
            {
                if (Amount(items, pair.Key) <= pair.Value)
                    continue;
                pActor.addExperience(Main.JobXpAmount);
                return;
            }
        }

        private static int Amount(Dictionary<string, ResourceContainer> items, string key)
        {
            ResourceContainer item;
            return items != null && items.TryGetValue(key, out item) ? item.amount : 0;
        }
    }
}

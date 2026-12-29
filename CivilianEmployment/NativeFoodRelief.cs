using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NeoModLoader.api;
using ai.behaviours;

namespace DivineDynasties.CivilianEmployment
{
    public sealed partial class CivilianEmploymentMod
    {
        private static bool foodReliefHookActive;
        private static Func<Kingdom,int> enactedFoodRelief;
        private static bool requireKnownFoodPolicy;
        public static bool IsNativeFoodReliefActive() => foodReliefHookActive;

        private static void InstallFoodRelief(Harmony harmony)
        {
            var execute = AccessTools.DeclaredMethod(typeof(CityBehSupplyKingdomCities), "execute", new[] { typeof(City) });
            if (execute == null || execute.IsStatic || execute.ReturnType != typeof(BehResult))
                return;
            var owners = Harmony.GetPatchInfo(execute);
            if (owners != null && (owners.Prefixes.Count != 0 || owners.Transpilers.Count != 0))
            {
                LogInfo("[CivilianEmployment] Native city supply decision already owned; preserving that implementation.");
                return;
            }
            var policies = AccessTools.TypeByName("DiplomacyOverhaul.Policies");
            var law = policies?.GetMethod("EffectiveCivicFoodRelief",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, null, new[] { typeof(Kingdom) }, null);
            if (law != null)
            {
                requireKnownFoodPolicy = true;
                if (law.ReturnType == typeof(int) && !law.ContainsGenericParameters)
                    enactedFoodRelief = (Func<Kingdom, int>)Delegate.CreateDelegate(typeof(Func<Kingdom, int>), law, false);
                if (enactedFoodRelief == null)
                    LogInfo("[CivilianEmployment] Unsupported civic food policy API; retaining stock order.");
            }
            harmony.Patch(execute, transpiler: new HarmonyMethod(typeof(CivilianEmploymentMod), nameof(InsertReliefOrder)));
        }

        private static IEnumerable<CodeInstruction> InsertReliefOrder(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            var instructions = code.ToList();
            var locals = original.GetMethodBody().LocalVariables;
            var cityOrders = instructions.Select((ins, index) => (ins, index))
                .Where(pair => pair.ins.opcode == OpCodes.Call && pair.ins.operand is MethodInfo method &&
                    method.DeclaringType == typeof(Randy) && method.Name == "LoopRandom" && method.IsGenericMethod &&
                    method.GetGenericArguments().SequenceEqual(new[] { typeof(City) })).Select(pair => pair.index).ToArray();
            var share = AccessTools.DeclaredMethod(typeof(CityBehSupplyKingdomCities), "shareResource",
                new[] { typeof(City), typeof(City), typeof(CityStorageSlot) });
            if (cityOrders.Length != 1 || locals.Count < 2 || locals[1].LocalType != typeof(ListPool<CityStorageSlot>) ||
                share == null || instructions.Count(ins => ins.opcode == OpCodes.Call && Equals(ins.operand, share)) != 1)
                return instructions;
            var index = cityOrders[0] + 1;
            if (index >= instructions.Count || instructions[index].opcode != OpCodes.Callvirt ||
                !(instructions[index].operand is MethodInfo get) || get.DeclaringType != typeof(IEnumerable<City>) ||
                get.Name != nameof(IEnumerable<City>.GetEnumerator) || instructions[index].labels.Count != 0 ||
                instructions[index].blocks.Count != 0)
                return instructions;
            instructions.InsertRange(index, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldloc_1),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CivilianEmploymentMod), nameof(PreferFoodRelief)))
            });
            foodReliefHookActive = true;
            LogInfo("[CivilianEmployment] Food-only shortage preference inserted before native recipient matching.");
            return instructions;
        }

        private static IEnumerable<City> PreferFoodRelief(IEnumerable<City> randomized, City donor,
            ListPool<CityStorageSlot> slots)
        {
            // This is intentionally a single-food-slot case. Do not promote a starving
            // city into a mixed shipment that could actually deliver a nonfood resource.
            if (donor?.kingdom == null || slots.Count != 1 ||
                (requireKnownFoodPolicy && (enactedFoodRelief == null || enactedFoodRelief(donor.kingdom) != 1)))
                return randomized;
            int cities = donor.kingdom.countCities();
            if (cities < 2 || cities > 16)
                return randomized;

            var slot = slots[0];
            var asset = slot?.asset;
            if (asset == null || !asset.food || asset.supply_give <= 0 || asset.supply_bound_take <= 0 ||
                slot.amount <= asset.supply_bound_give || slot.amount - asset.supply_give < asset.supply_bound_give)
                return randomized;
            return ReliefOrder.MoveFirstEligible(randomized, recipient =>
                recipient != null && recipient != donor && recipient.kingdom == donor.kingdom &&
                recipient.hasStockpiles() && recipient.getTotalFood() == 0 && recipient.countFoodTotal() == 0 &&
                recipient.getResourcesAmount(slot.id) < asset.supply_bound_take);
        }
    }

    public static class ReliefOrder
    {
        public static IEnumerable<T> MoveFirstEligible<T>(IEnumerable<T> randomized, Func<T, bool> eligible)
        {
            var prefix = new List<T>(16);
            using (var values = randomized.GetEnumerator())
            {
                while (prefix.Count < 16 && values.MoveNext())
                {
                    T current = values.Current;
                    if (eligible(current))
                    {
                        yield return current;
                        foreach (var previous in prefix)
                            yield return previous;
                        while (values.MoveNext())
                            yield return values.Current;
                        yield break;
                    }
                    prefix.Add(current);
                }

                foreach (var previous in prefix)
                    yield return previous;
                if (prefix.Count == 16)
                    while (values.MoveNext())
                        yield return values.Current;
            }
        }
    }
}


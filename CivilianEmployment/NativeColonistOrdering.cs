using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DivineDynasties.CivilianEmployment
{
    public sealed partial class CivilianEmploymentMod
    {
        private static void InstallColonistOrdering(Harmony harmony)
        {
            var method = AccessTools.DeclaredMethod(typeof(BehKingCheckNewCityFoundation), "moveSomeUnitsToNewCity",
                new[] { typeof(City), typeof(City) });
            if (method == null || method.IsStatic || method.ReturnType != typeof(void))
                return;
            var existing = Harmony.GetPatchInfo(method);
            if (existing != null && (existing.Prefixes.Count != 0 || existing.Transpilers.Count != 0))
            {
                LogInfo("[CivilianEmployment] Colony reassignment is owned by another mod; preserving it.");
                return;
            }
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(CivilianEmploymentMod), nameof(InsertColonistOrdering)));
        }

        private static IEnumerable<CodeInstruction> InsertColonistOrdering(IEnumerable<CodeInstruction> code)
        {
            var instructions = code.ToList();
            var order = instructions.Select((ins, idx) => (ins, idx))
                .Where(x => x.ins.opcode == OpCodes.Call && x.ins.operand is MethodInfo m &&
                    m.DeclaringType == typeof(Randy) && m.Name == "LoopRandom" && m.IsGenericMethod &&
                    m.GetGenericArguments().SequenceEqual(new[] { typeof(Actor) }) &&
                    m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(List<Actor>) }))
                .Select(x => x.idx).ToArray();
            var owner = typeof(BehKingCheckNewCityFoundation);
            int NativeCalls(string name, params Type[] args)
            {
                var method = AccessTools.DeclaredMethod(owner, name, args);
                return method == null ? 0 : instructions.Count(i => i.opcode == OpCodes.Call && Equals(i.operand, method));
            }
            if (order.Length != 1 || order[0] < 2 || order[0] + 1 >= instructions.Count ||
                instructions[order[0]-2].opcode != OpCodes.Ldarg_2 ||
                instructions[order[0]-1].opcode != OpCodes.Callvirt ||
                !(instructions[order[0]-1].operand is MethodInfo residents) || residents.Name != "get_units" ||
                residents.ReturnType != typeof(List<Actor>) ||
                NativeCalls("isPossibleToMoveUnitToCity", typeof(Actor), typeof(City)) != 1 ||
                NativeCalls("moveToCity", typeof(Actor), typeof(City)) != 1 ||
                NativeCalls("checkUnitFamilyAndLovers", typeof(Actor), typeof(City), typeof(int)) != 1)
                return instructions;
            int insert = order[0]+1;
            if (instructions[insert].opcode != OpCodes.Callvirt ||
                !(instructions[insert].operand is MethodInfo get) || get.DeclaringType != typeof(IEnumerable<Actor>) ||
                get.Name != nameof(IEnumerable<Actor>.GetEnumerator) ||
                instructions[insert].labels.Count != 0 || instructions[insert].blocks.Count != 0)
                return instructions;
            instructions.InsertRange(insert, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CivilianEmploymentMod), nameof(ProtectShortStaff)))
            });
            LogInfo("[CivilianEmployment] Same-island colonist order preserves critically understaffed donor occupations.");
            return instructions;
        }

        private static IEnumerable<Actor> ProtectShortStaff(IEnumerable<Actor> randomized, City target, City donor)
        {
            int count = donor?.units?.Count ?? 0;
            if (count < 2 || count > 64 || target == null || target == donor ||
                donor.kingdom == null || target.kingdom != donor.kingdom || !donor.isAlive() || !target.isAlive() ||
                donor.jobs == null || donor.isGettingCaptured() || target.isGettingCaptured())
                return randomized;
            var from = donor.getTile(false);
            var to = target.getTile(false);
            if (from?.region?.island == null || to?.region?.island == null ||
                from.region.island != to.region.island || !from.reachableFrom(to))
                return randomized;
            var library = AssetManager.citizen_job_library;
            bool Critical(CitizenJobAsset job, string id)
            {
                return job != null && job.id == id && !job.only_leaders && job.should_be_assigned == null &&
                    library?.list_priority_normal != null && library.list_priority_normal.Contains(job) &&
                    library.list_priority_high != null && !library.list_priority_high.Contains(job) &&
                    library.list_priority_high_food != null && !library.list_priority_high_food.Contains(job) &&
                    ColonistOrdering.IsCriticallyStaffed(donor.jobs.countCurrentJobs(job), donor.jobs.countOccupied(job));
            }
            var wood = CitizenJobLibrary.woodcutter;
            var mine = CitizenJobLibrary.miner;
            var deposit = CitizenJobLibrary.miner_deposit;
            bool protectWood = Critical(wood, "woodcutter"), protectMine = Critical(mine, "miner"),
                protectDeposit = Critical(deposit, "miner_deposit");
            if (!protectWood && !protectMine && !protectDeposit)
                return randomized;

            // Order only. The original chooser still owns age, exclusion,
            // families, transfer, quantities, and all restored list behavior.
            return ColonistOrdering.Defer(randomized, worker => worker != null && worker.city == donor &&
                (protectWood && worker.citizen_job == wood || protectMine && worker.citizen_job == mine ||
                 protectDeposit && worker.citizen_job == deposit));
        }
    }

    public static class ColonistOrdering
    {
        public static bool IsCriticallyStaffed(int demand, int occupied) => occupied == 1 && demand >= 2;

        public static IEnumerable<T> Defer<T>(IEnumerable<T> source, Func<T, bool> retainAtSource)
        {
            List<T> deferred = null;
            int examined = 0;
            foreach (T entry in source)
            {
                if (examined++ < 64 && retainAtSource(entry))
                {
                    if (deferred == null) deferred = new List<T>(3);
                    deferred.Add(entry);
                }
                else yield return entry;
            }
            if (deferred != null)
                foreach (T entry in deferred)
                    yield return entry;
        }
    }
}


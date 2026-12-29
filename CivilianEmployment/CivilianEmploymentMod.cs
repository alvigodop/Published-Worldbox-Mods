using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NeoModLoader.api;

namespace DivineDynasties.CivilianEmployment
{
    public sealed partial class CivilianEmploymentMod : BasicMod<CivilianEmploymentMod>
    {
        private const string Owner = "driftai.worldbox.civilian-employment";
        private static Func<City, CitizenJobAsset, City, Actor, bool> assignNative;
        private static bool timberOn, vacanciesOn, mineralAptitudeOn, broadAptitudeOn;
        internal static bool EvacuationOn { get; private set; }
        internal static bool OverseasMigrationOn { get; private set; }

        protected override void OnModLoad()
        {
            try
            {
                var choices = GetConfig()?["Civilian"];
                EvacuationOn = choices != null && choices.TryGetValue("CivilianEvacuation", out ModConfigItem evac) && evac.BoolVal;
                OverseasMigrationOn = choices != null && choices.TryGetValue("OverseasCivilianMigration", out ModConfigItem over) && over.BoolVal;
                if (choices != null && choices.TryGetValue("AutomaticResidentMigration", out ModConfigItem migration) && migration.BoolVal)
                {
                    NativeResidentMigration.Bind();
                    LogInfo("[CivilianEmployment] Automatic resident migration: " + NativeResidentMigration.Status);
                }
                if (choices != null && choices.TryGetValue("NativeColonistOrdering", out ModConfigItem colonist) && colonist.BoolVal)
                    InstallColonistOrdering(new Harmony(Owner));
                if (choices != null && choices.TryGetValue("FoodReliefPriority", out ModConfigItem relief) && relief.BoolVal)
                    InstallFoodRelief(new Harmony(Owner));
                timberOn=choices!=null && choices.TryGetValue("TimberShortageStaffing",out ModConfigItem timber) && timber.BoolVal;
                vacanciesOn=choices!=null && choices.TryGetValue("NativeVacancyStaffing",out ModConfigItem vacancies) && vacancies.BoolVal;
                mineralAptitudeOn=choices!=null && choices.TryGetValue("NativeMinerAptitude",out ModConfigItem aptitude) && aptitude.BoolVal;
                broadAptitudeOn=choices!=null && choices.TryGetValue("BroadAptitudeHiring",out ModConfigItem broad) && broad.BoolVal;
                if (!timberOn && !vacanciesOn && !broadAptitudeOn) return;
            }
            catch (KeyNotFoundException) { return; }

            var target = AccessTools.DeclaredMethod(typeof(City), "setCitizenJob", new[] {typeof(Actor)});
            if (target == null || target.IsStatic || target.ReturnType != typeof(void))
            {
                LogInfo("[CivilianEmployment] Native career decision signature unsupported; keeping stock.");
                return;
            }
            var nativeCheck = AccessTools.DeclaredMethod(typeof(City), "checkCitizenJob",
                new[] {typeof(CitizenJobAsset), typeof(City), typeof(Actor)});
            if (nativeCheck == null || nativeCheck.IsStatic || nativeCheck.ReturnType != typeof(bool))
            {
                LogInfo("[CivilianEmployment] Native job transaction signature unsupported; keeping stock.");
                return;
            }
            try { assignNative = AccessTools.MethodDelegate<Func<City, CitizenJobAsset, City, Actor, bool>>(nativeCheck); }
            catch (Exception error)
            {
                LogInfo("[CivilianEmployment] Native job transaction delegate unavailable; keeping stock: " + error.GetType().Name);
                return;
            }
            var owners = Harmony.GetPatchInfo(target);
            if (owners != null && owners.Transpilers.Count != 0)
            {
                LogInfo("[CivilianEmployment] Normal career decision already rewritten; keeping the existing owner.");
                return;
            }
            new Harmony(Owner).Patch(target, transpiler: new HarmonyMethod(
                typeof(CivilianEmploymentMod), nameof(InsertTimberFirstRefusal)));
        }

        private static IEnumerable<CodeInstruction> InsertTimberFirstRefusal(IEnumerable<CodeInstruction> code,
            ILGenerator generator)
        {
            var instructions = code.ToList();
            var library = AccessTools.Field(typeof(AssetManager), "citizen_job_library");
            var normal = AccessTools.Field(typeof(CitizenJobLibrary), "list_priority_normal");
            var high = AccessTools.Field(typeof(CitizenJobLibrary), "list_priority_high");
            var food = AccessTools.Field(typeof(CitizenJobLibrary), "list_priority_high_food");
            var draft = AccessTools.DeclaredMethod(typeof(City), "tryToMakeWarrior", new[] {typeof(Actor)});
            var assign = AccessTools.DeclaredMethod(typeof(City), "checkCitizenJob",
                new[] {typeof(CitizenJobAsset), typeof(City), typeof(Actor)});
            int IndexOfUnique(OpCode opcode, MemberInfo member)
            {
                if (member == null)
                    return -1;
                var positions = Enumerable.Range(0, instructions.Count)
                    .Where(i => instructions[i].opcode == opcode && Equals(instructions[i].operand, member)).ToArray();
                return positions.Length == 1 ? positions[0] : -1;
            }
            int first = IndexOfUnique(OpCodes.Ldfld, normal) - 1;
            int urgent = IndexOfUnique(OpCodes.Ldfld, high);
            int hunger = IndexOfUnique(OpCodes.Ldfld, food);
            int recruitment = IndexOfUnique(OpCodes.Call, draft);
            int assignment = IndexOfUnique(OpCodes.Call, assign);
            if (first <= 0 || first + 2 >= instructions.Count || recruitment < 0 ||
                !(recruitment < urgent && urgent < hunger && hunger < first && first < assignment) ||
                instructions[first].opcode != OpCodes.Ldsfld || !Equals(instructions[first].operand, library) ||
                instructions[first - 1].opcode != OpCodes.Ret ||
                (instructions[first + 2].opcode != OpCodes.Stloc_0 && instructions[first + 2].opcode != OpCodes.Stloc_S
                    && instructions[first + 2].opcode != OpCodes.Stloc) ||
                instructions[first].labels.Count == 0 || instructions[first + 1].labels.Count != 0 ||
                instructions.Any(item => item.blocks.Count != 0))
            {
                LogInfo("[CivilianEmployment] Native normal job lane shape unsupported; keeping stock.");
                return instructions;
            }

            var prefer = AccessTools.DeclaredMethod(typeof(CivilianEmploymentMod), nameof(TryWorkPreference));
            var fallThrough = generator.DefineLabel();
            var begin = new CodeInstruction(OpCodes.Ldarg_0);
            begin.labels.AddRange(instructions[first].labels);
            instructions[first].labels.Clear();
            instructions[first].labels.Add(fallThrough);
            instructions.InsertRange(first, new[]
            {
                begin, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, prefer),
                new CodeInstruction(OpCodes.Brfalse, fallThrough), new CodeInstruction(OpCodes.Ret)
            });
            LogInfo("[CivilianEmployment] Ordinary shortage and vacancy preference inserted after guard, urgent and hunger lanes.");
            return instructions;
        }

        private static bool TryWorkPreference(City city, Actor actor)
        {
            if (actor == null || city == null || actor.city != city || !actor.isAlive() || !actor.isAdult() ||
                !actor.isProfession(UnitProfession.Unit) || actor.isKing() || actor.isCityLeader())
                return false;
            if (timberOn && TryTimberPreference(city,actor)) return true;
            if (!vacanciesOn || !city.hasAnyFood() || city.jobs==null) return false;
            var library = AssetManager.citizen_job_library;
            if (library?.list_priority_normal == null || library.list_priority_high == null ||
                library.list_priority_high_food == null)
                return false;

            NativeVacancyPriority.Staffing Available(CitizenJobAsset role, string id)
            {
                if (role == null || role.id != id || !role.common_job || role.only_leaders ||
                    role.should_be_assigned != null || role.unit_job_default != id ||
                    !library.list_priority_normal.Contains(role) || library.list_priority_high.Contains(role) ||
                    library.list_priority_high_food.Contains(role) || !city.jobs.hasJob(role))
                    return default;
                return NativeVacancyPriority.Staffing.FromBoard(city.jobs.countCurrentJobs(role),
                    city.jobs.countOccupied(role));
            }

            var wood = CitizenJobLibrary.woodcutter;
            var miner = CitizenJobLibrary.miner;
            var deposit = CitizenJobLibrary.miner_deposit;
            var farm = CitizenJobLibrary.farmer;
            var sanitation = CitizenJobLibrary.manure_cleaner;
            var woodSlots = Available(wood, "woodcutter");
            var mineSlots = Available(miner, "miner");
            var depositSlots = Available(deposit, "miner_deposit");
            var farmSlots = Available(farm, "farmer");
            var sanitationSlots = Available(sanitation, "manure_cleaner");
            int choice = NativeVacancyPriority.PreferredByCoverage(woodSlots, mineSlots, depositSlots, farmSlots,
                sanitationSlots, depositSlots.Open >= 2 && mineralAptitudeOn && actor.hasTrait("miner"));
            switch (choice)
            {
                case NativeVacancyPriority.Woodcutting: return assignNative(city, wood, city, actor);
                case NativeVacancyPriority.Mining: return assignNative(city, miner, city, actor);
                case NativeVacancyPriority.DepositMining: return assignNative(city, deposit, city, actor);
                case NativeVacancyPriority.Farming: return assignNative(city, farm, city, actor);
                case NativeVacancyPriority.Sanitation: return assignNative(city, sanitation, city, actor);
            }
            if (!broadAptitudeOn) return false;
            return TryBroadAptitudeHiring(city, actor, library);
        }

        private static bool TryBroadAptitudeHiring(City city, Actor actor, CitizenJobLibrary library)
        {
            var openRoles = new List<OpenRole>(8);
            var roleAssets = new Dictionary<string, CitizenJobAsset>(StringComparer.Ordinal);
            foreach (var role in library.list_priority_normal)
            {
                if (role == null || string.IsNullOrEmpty(role.id) || !role.common_job || role.only_leaders ||
                    role.should_be_assigned != null || library.list_priority_high.Contains(role) ||
                    library.list_priority_high_food.Contains(role) || !city.jobs.hasJob(role))
                    continue;
                int demand = city.jobs.countCurrentJobs(role);
                int filled = city.jobs.countOccupied(role);
                int open = NativeVacancyPriority.Vacancies(demand, filled);
                if (open <= 0) continue;
                openRoles.Add(new OpenRole(role.id, open, filled));
                roleAssets[role.id] = role;
            }
            if (openRoles.Count == 0) return false;

            var profile = new WorkerProfile(
                actor.stewardship, actor.intelligence, actor.warfare, actor.level,
                actor.hasTrait("miner"),
                actor.hasTrait("strong") || actor.hasTrait("giant") || actor.hasTrait("tough"),
                actor.hasTrait("agile") || actor.hasTrait("fast"),
                actor.hasTrait("wise") || actor.hasTrait("genius"),
                actor.hasTrait("eagle_eyed"),
                actor.hasTrait("peaceful") || actor.hasTrait("content"));

            string bestId = CivilianAptitude.ChooseBestOpenRole(openRoles, profile);
            if (bestId != null && roleAssets.TryGetValue(bestId, out var chosen))
                return assignNative(city, chosen, city, actor);
            return false;
        }

        private static bool TryTimberPreference(City city, Actor actor)
        {
            int wood = city.getResourcesAmount("wood");
            if (wood < 0 || wood >= TimberPriority.DeficitBelow)
                return false;

            // The build-719 woodcutter is in the ordinary list and has no
            // extra assignment callback. Decline a foreign redefinition,
            // leaving the stock matcher to apply that definition normally.
            var library = AssetManager.citizen_job_library;
            var woodcutter = CitizenJobLibrary.woodcutter;
            if (woodcutter == null || woodcutter.id != "woodcutter" || woodcutter.only_leaders ||
                woodcutter.should_be_assigned != null || library?.list_priority_normal == null ||
                library.list_priority_high == null || library.list_priority_high_food == null ||
                !library.list_priority_normal.Contains(woodcutter) ||
                library.list_priority_high.Contains(woodcutter) || library.list_priority_high_food.Contains(woodcutter))
                return false;

            var jobs = city.jobs;
            if (jobs == null || !TimberPriority.Prefer(wood, city.hasAnyFood(), jobs.hasJob(woodcutter)))
                return false;

            // The original city method owns permission, slot reservation,
            // actor assignment and the decision to stop the native search.
            // Do not catch and restart if this native transaction throws.
            return assignNative(city, woodcutter, city, actor);
        }
    }
}



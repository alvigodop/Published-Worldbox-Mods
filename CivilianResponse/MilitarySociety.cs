using System;
using System.Reflection;
using ai.behaviours;
using HarmonyLib;
using NeoModLoader;

namespace DivineDynasties.CivilianResponse
{
    public static class MilitarySocietyObservation
    {
        private static MapStats epoch;
        private static int retreats, desertions, veteranPromotions, drillsCompleted;
        private static int resupplies, forages;

        private static void EnsureEpoch()
        {
            var cur = World.world?.map_stats;
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                retreats = desertions = veteranPromotions = drillsCompleted = 0;
                resupplies = forages = 0;
            }
        }

        internal static void CountRetreat() { EnsureEpoch(); retreats++; }
        internal static void CountDesertion() { EnsureEpoch(); desertions++; }
        internal static void CountVeteran() { EnsureEpoch(); veteranPromotions++; }
        internal static void CountDrill() { EnsureEpoch(); drillsCompleted++; }
        internal static void CountResupply() { EnsureEpoch(); resupplies++; }
        internal static void CountForage() { EnsureEpoch(); forages++; }

        public static void Snapshot(out int retreatCount, out int desertionCount, out int veteranCount)
        {
            EnsureEpoch();
            retreatCount = retreats;
            desertionCount = desertions;
            veteranCount = veteranPromotions;
        }

        public static int DrillsCompleted { get { EnsureEpoch(); return drillsCompleted; } }

        public static void SnapshotLogistics(out int resupplyCount, out int forageCount, out int lowSupplyArmies)
        {
            EnsureEpoch();
            resupplyCount = resupplies;
            forageCount = forages;
            lowSupplyArmies = MilitarySocietyHooks.CountLowSupplyArmies();
        }
    }

    // Pure military morale, tactical wounded retreat, desertion, and veteran
    // readiness logic composing Diplomacy Overhaul's arrears and Frontiers' combat.
    public static class MilitaryDoctrine
    {
        public const int MinKillsForVeteran = 5;
        public const int MinLevelForVeteran = 4;
        public const int MinCityFoodForResupply = 20;
        public const int LowSupplyThreshold = 25;

        public static int SupplyMoraleModifier(int supplyLevel)
        {
            if (supplyLevel <= 15) return -15;
            if (supplyLevel <= 35) return -8;
            if (supplyLevel >= 80) return 4;
            return 0;
        }

        public static int UpdateCampaignSupply(
            int currentSupply, bool inFriendlyTerritory, bool cityHasFoodSurplus,
            bool fertileTile, int armySize, out bool resupplied, out bool foraged)
        {
            resupplied = false;
            foraged = false;
            int supply = Math.Max(0, Math.Min(100, currentSupply));
            if (inFriendlyTerritory)
            {
                if (cityHasFoodSurplus && supply < 85)
                {
                    resupplied = true;
                    return 100;
                }
                int drain = fertileTile ? 1 : 3;
                return Math.Max(20, supply - drain);
            }
            int sizePenalty = armySize >= 25 ? 3 : 0;
            if (fertileTile)
            {
                foraged = true;
                return Math.Max(0, supply - (6 + sizePenalty));
            }
            return Math.Max(0, supply - (12 + sizePenalty));
        }

        public static int EvaluateMorale(
            int hpPercent, int armySize, bool hasLivingCaptain, bool captainVeteran,
            bool cityUnpaidArrears, int warAgeYears, bool isVeteran)
        {
            return EvaluateMoraleWithSupply(hpPercent, armySize, hasLivingCaptain, captainVeteran,
                cityUnpaidArrears, warAgeYears, isVeteran, 75);
        }

        public static int EvaluateMoraleWithSupply(
            int hpPercent, int armySize, bool hasLivingCaptain, bool captainVeteran,
            bool cityUnpaidArrears, int warAgeYears, bool isVeteran, int supplyLevel)
        {
            int morale = 55;
            if (hpPercent <= 20) morale -= 30;
            else if (hpPercent <= 35) morale -= 18;
            else if (hpPercent >= 80) morale += 10;

            if (hasLivingCaptain) morale += captainVeteran ? 18 : 10;
            else morale -= 15;

            if (armySize >= 15) morale += 8;
            else if (armySize <= 3) morale -= 10;

            if (cityUnpaidArrears) morale -= 22;
            if (warAgeYears >= 6) morale -= Math.Min(18, (warAgeYears - 5) * 3);
            if (isVeteran) morale += 12;
            morale += SupplyMoraleModifier(supplyLevel);

            return Math.Max(0, Math.Min(100, morale));
        }

        public static bool ShouldTacticalRetreat(
            int hpPercent, int morale, bool isKing, bool isCityLeader, bool fearlessOrMad)
        {
            if (isKing || isCityLeader || fearlessOrMad) return false;
            if (hpPercent <= 25 && morale <= 45) return true;
            if (hpPercent <= 35 && morale <= 30) return true;
            return false;
        }

        public static bool ShouldDesert(
            int morale, bool cityUnpaidArrears, int warAgeYears,
            bool isKing, bool isCityLeader, bool isCaptain, bool loyalOrVeteran)
        {
            if (isKing || isCityLeader || isCaptain || loyalOrVeteran) return false;
            if (!cityUnpaidArrears && warAgeYears < 8) return false;
            return morale <= 15;
        }

        public static bool QualifiesForVeteran(int kills, int level, bool alreadyVeteran)
        {
            return !alreadyVeteran && kills >= MinKillsForVeteran && level >= MinLevelForVeteran;
        }

        public static int CaptainVictoryXp(int captainLevel, bool canLevelUp)
        {
            if (!canLevelUp || captainLevel < 0) return 0;
            return captainLevel >= 8 ? 2 : 4;
        }

        // Peacetime reserve/readiness drill XP for junior soldiers under a living captain.
        // Capped below veteran level (level < 4) so drills prepare reserves without
        // replacing real combat veterancy.
        public const int MaxDrillLevel = 3;

        public static int PeacetimeDrillXp(int soldierLevel, int captainLevel, bool hasLivingCaptain, bool canLevelUp)
        {
            if (!hasLivingCaptain || !canLevelUp || soldierLevel < 0 || soldierLevel > MaxDrillLevel)
                return 0;
            return captainLevel >= 5 ? 3 : 2;
        }
    }

    internal static class MilitarySocietyHooks
    {
        private const string DiplomacyUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private const double DrillCooldown = 45.0;
        private const double SupplyCooldown = 20.0;
        private const int MaxTrackedArmies = 512;
        private static bool installed;
        private static bool unpaidBound;
        private static Func<City, bool> cityUnpaidArrears;
        private static readonly System.Collections.Generic.Dictionary<long, double> lastDrillByArmy =
            new System.Collections.Generic.Dictionary<long, double>();
        private sealed class ArmySupplyState
        {
            internal int Supply = 100;
            internal double LastTickTime;
        }
        private static readonly System.Collections.Generic.Dictionary<long, ArmySupplyState> supplyByArmy =
            new System.Collections.Generic.Dictionary<long, ArmySupplyState>();
        private static MapStats drillEpoch;

        private static void EnsureEpoch()
        {
            var cur = World.world?.map_stats;
            if (!ReferenceEquals(cur, drillEpoch))
            {
                drillEpoch = cur;
                lastDrillByArmy.Clear();
                supplyByArmy.Clear();
            }
        }

        internal static int CountLowSupplyArmies()
        {
            EnsureEpoch();
            int low = 0;
            foreach (var kv in supplyByArmy)
                if (kv.Value.Supply <= MilitaryDoctrine.LowSupplyThreshold) low++;
            return low;
        }

        internal static int GetSupplyLevel(Army army)
        {
            if (army == null) return 100;
            EnsureEpoch();
            long id = army.getID();
            return supplyByArmy.TryGetValue(id, out var s) ? s.Supply : 100;
        }

        // Campaign logistics & foraging evaluation for one army (throttled per army).
        // Exposed internally so both live hooks and controlled Rig tests invoke the exact same path.
        public static int UpdateArmySupply(Army army, bool force = false)
        {
            if (!installed || army == null || World.world?.map_stats == null) return 100;
            EnsureEpoch();
            long armyId = army.getID();
            if (armyId <= 0) return 100;
            var cap = army.getCaptain();
            if (cap == null || !cap.isAlive() || cap.current_tile == null) return 100;

            double now = World.world.getCurWorldTime();
            if (!supplyByArmy.TryGetValue(armyId, out var state))
            {
                if (supplyByArmy.Count >= MaxTrackedArmies) supplyByArmy.Clear();
                state = new ArmySupplyState { Supply = 100, LastTickTime = now - SupplyCooldown };
                supplyByArmy[armyId] = state;
            }
            if (!force && now - state.LastTickTime < SupplyCooldown && now >= state.LastTickTime)
                return state.Supply;
            state.LastTickTime = now;

            var kingdom = army.getKingdom();
            var tile = cap.current_tile;
            var tileCity = tile.zone?.city;
            bool friendly = tileCity != null && tileCity.isAlive() && kingdom != null &&
                (ReferenceEquals(tileCity.kingdom, kingdom) ||
                 (kingdom.hasAlliance() && tileCity.kingdom != null && ReferenceEquals(kingdom.getAlliance(), tileCity.kingdom.getAlliance())));

            City supplyCity = friendly ? tileCity : null;
            bool hasSurplus = supplyCity != null && supplyCity.getTotalFood() >= MilitaryDoctrine.MinCityFoodForResupply;
            bool fertile = tile.Type != null && tile.Type.ground && !tile.Type.liquid &&
                (tile.Type.is_biome || tile.Type.biome_asset != null);

            int next = MilitaryDoctrine.UpdateCampaignSupply(
                state.Supply, friendly, hasSurplus, fertile, army.countUnits(),
                out bool resupplied, out bool foraged);

            if (resupplied && supplyCity != null)
            {
                var food = supplyCity.getRandomSuitableFood(cap.subspecies);
                if (food != null)
                {
                    supplyCity.takeResource(food.id, 1);
                    MilitarySocietyObservation.CountResupply();
                }
                else
                {
                    next = state.Supply;
                }
            }
            else if (foraged)
            {
                MilitarySocietyObservation.CountForage();
            }

            state.Supply = next;
            return next;
        }

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            harmony.CreateClassProcessor(typeof(CombatMoraleRetreatPatch)).Patch();
            harmony.CreateClassProcessor(typeof(VeteranCombatProgressionPatch)).Patch();
            harmony.CreateClassProcessor(typeof(PeacetimeDrillPatch)).Patch();
        }

        private static bool IsCityUnpaid(City city)
        {
            if (city == null || !city.isAlive()) return false;
            if (!unpaidBound)
            {
                unpaidBound = true;
                try
                {
                    foreach (var mod in WorldBoxMod.LoadedMods)
                    {
                        var decl = mod?.GetDeclaration();
                        if (decl == null || !string.Equals(decl.UID, DiplomacyUid, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var t = mod.GetType().Assembly.GetType("DiplomacyOverhaul.Treasury", false, false);
                        var m = t?.GetMethod("Unpaid", BindingFlags.Public | BindingFlags.Static, null,
                            new[] { typeof(City) }, null);
                        if (m?.ReturnType == typeof(bool))
                            cityUnpaidArrears = (Func<City, bool>)Delegate.CreateDelegate(
                                typeof(Func<City, bool>), m, false);
                        break;
                    }
                }
                catch (Exception) { }
            }
            if (cityUnpaidArrears == null) return false;
            try { return cityUnpaidArrears(city); }
            catch (Exception) { return false; }
        }

        private static int LongestWarAge(Kingdom kingdom)
        {
            if (kingdom == null || World.world?.wars == null) return 0;
            int maxAge = 0;
            foreach (var war in kingdom.getWars(false))
            {
                if (war == null || war.hasEnded()) continue;
                int age = war.getAge();
                if (age > maxAge) maxAge = age;
            }
            return maxAge;
        }

        [HarmonyPatch(typeof(BehFightCheckEnemyIsOk), "execute", new[] { typeof(Actor) })]
        private static class CombatMoraleRetreatPatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Actor __0, ref BehResult __result)
            {
                if (!installed || __0 == null || !__0.isAlive() || !__0.isWarrior() || !__0.isKingdomCiv())
                    return true;
                int maxHp = __0.getMaxHealth();
                if (maxHp <= 0) return true;
                int hpPct = (__0.getHealth() * 100) / maxHp;
                if (hpPct > 35) return true; // Fast path: healthy soldiers skip morale retreat check.

                try
                {
                    var city = __0.city;
                    var army = __0.army;
                    var captain = army?.getCaptain();
                    bool hasCap = captain != null && captain.isAlive();
                    bool capVet = hasCap && captain.hasTrait("veteran");
                    int size = army != null ? army.countUnits() : 1;
                    bool unpaid = IsCityUnpaid(city);
                    int warAge = LongestWarAge(__0.kingdom);
                    bool vet = __0.hasTrait("veteran");
                    bool fearless = __0.hasTrait("madness") || __0.hasTrait("bloodlust") || __0.hasTrait("savage");

                    int supply = army != null ? UpdateArmySupply(army) : 100;
                    int morale = MilitaryDoctrine.EvaluateMoraleWithSupply(hpPct, size, hasCap, capVet, unpaid, warAge, vet, supply);
                    if (MilitaryDoctrine.ShouldDesert(morale, unpaid, warAge,
                        __0.isKing(), __0.isCityLeader(), __0.is_army_captain, vet))
                    {
                        __0.clearAttackTarget();
                        __0.stopBeingWarrior();
                        MilitarySocietyObservation.CountDesertion();
                        __result = BehResult.Stop;
                        return false;
                    }

                    if (MilitaryDoctrine.ShouldTacticalRetreat(hpPct, morale,
                        __0.isKing(), __0.isCityLeader(), fearless))
                    {
                        var safeTile = city != null && city.isAlive() && !city.isGettingCaptured()
                            ? city.getTile() : null;
                        var curTile = __0.current_tile;
                        bool sameIsland = safeTile != null && curTile != null &&
                            ReferenceEquals(safeTile.region?.island, curTile.region?.island);
                        bool nearShoreWade = safeTile != null && curTile != null &&
                            curTile.Type != null && curTile.Type.liquid &&
                            Toolbox.SquaredDistTile(curTile, safeTile) <= 900;
                        if (sameIsland || nearShoreWade)
                        {
                            __0.clearAttackTarget();
                            __0.goTo(safeTile, nearShoreWade, false, false, 0);
                            MilitarySocietyObservation.CountRetreat();
                            __result = BehResult.Stop;
                            return false;
                        }
                    }
                }
                catch (Exception) { }
                return true;
            }
        }

        [HarmonyPatch(typeof(Actor), "newKillAction", new[] { typeof(Actor), typeof(Kingdom), typeof(AttackType) })]
        private static class VeteranCombatProgressionPatch
        {
            private static void Postfix(Actor __instance)
            {
                if (!installed || __instance == null || !__instance.isAlive() || !__instance.isKingdomCiv())
                    return;
                try
                {
                    int kills = __instance.data != null ? __instance.data.kills : 0;
                    if (MilitaryDoctrine.QualifiesForVeteran(kills, __instance.level, __instance.hasTrait("veteran")))
                    {
                        __instance.addTrait("veteran");
                        MilitarySocietyObservation.CountVeteran();
                    }
                    var captain = __instance.army?.getCaptain();
                    if (captain != null && captain.isAlive() && !ReferenceEquals(captain, __instance))
                    {
                        int capXp = MilitaryDoctrine.CaptainVictoryXp(captain.level, captain.asset?.can_level_up == true);
                        if (capXp > 0) captain.addExperience(capXp);
                    }
                }
                catch (Exception) { }
            }
        }

        // Peacetime military training/drills when a captain gathers their company in peacetime.
        // Throttled per army (45 world-time units) and bounded to 16 junior soldiers per drill.
        [HarmonyPatch(typeof(BehWarriorCaptainWait), "execute", new[] { typeof(Actor) })]
        private static class PeacetimeDrillPatch
        {
            private static void Postfix(Actor __0, bool __runOriginal)
            {
                if (!installed || !__runOriginal || __0 == null || !__0.isAlive() || !__0.isKingdomCiv() ||
                    !__0.isArmyGroupLeader() || __0.army == null || World.world?.map_stats == null)
                    return;
                var kingdom = __0.kingdom;
                if (kingdom == null || !kingdom.isAlive())
                    return;
                try
                {
                    EnsureEpoch();
                    UpdateArmySupply(__0.army);
                    if (World.world.wars.hasWars(kingdom))
                        return;
                    var army = __0.army;
                    long armyId = army.getID();
                    double now = World.world.getCurWorldTime();
                    if (armyId <= 0) return;
                    if (lastDrillByArmy.TryGetValue(armyId, out double prev) && now - prev < DrillCooldown && now >= prev)
                        return;
                    if (lastDrillByArmy.Count >= MaxTrackedArmies) lastDrillByArmy.Clear();
                    lastDrillByArmy[armyId] = now;

                    var units = army.units;
                    if (units == null || units.Count < 2) return;
                    int trained = 0;
                    for (int i = 0; i < units.Count && trained < 16; i++)
                    {
                        var u = units[i];
                        if (u == null || !u.isAlive() || ReferenceEquals(u, __0) || !u.isWarrior()) continue;
                        int xp = MilitaryDoctrine.PeacetimeDrillXp(u.level, __0.level, true, u.asset?.can_level_up == true);
                        if (xp <= 0) continue;
                        u.addExperience(xp);
                        trained++;
                    }
                    if (trained > 0) MilitarySocietyObservation.CountDrill();
                }
                catch (Exception) { }
            }
        }
    }
}

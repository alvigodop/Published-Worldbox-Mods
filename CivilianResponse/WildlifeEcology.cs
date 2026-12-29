using System;
using ai.behaviours;
using HarmonyLib;

namespace DivineDynasties.CivilianResponse
{
    public static class WildlifeEcologyObservation
    {
        private static MapStats epoch;
        private static int breedingThrottled, huntsRestrained, herdMigrations, packFlanks;

        private static void EnsureEpoch()
        {
            var cur = World.world?.map_stats;
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                breedingThrottled = huntsRestrained = herdMigrations = packFlanks = 0;
            }
        }

        internal static void CountBreedingThrottled() { EnsureEpoch(); breedingThrottled++; }
        internal static void CountHuntRestrained() { EnsureEpoch(); huntsRestrained++; }
        internal static void CountHerdMigration() { EnsureEpoch(); herdMigrations++; }
        internal static void CountPackFlank() { EnsureEpoch(); packFlanks++; }

        public static void Snapshot(out int throttledCount, out int restrainedCount)
        {
            EnsureEpoch();
            throttledCount = breedingThrottled;
            restrainedCount = huntsRestrained;
        }

        public static int HerdMigrations { get { EnsureEpoch(); return herdMigrations; } }
        public static int PackFlanks { get { EnsureEpoch(); return packFlanks; } }
    }

    // Pure wildlife ecology carrying-capacity, predator/prey balance, and pack
    // restraint rules. Composes native animal AI, AnimalHerdering, LivingWorld,
    // and OceanBox without adding a duplicate animal manager or world scans.
    public static class EcologyRules
    {
        public const int MaxLocalSameSpecies = 14;
        public const int MaxLocalPredators = 6;
        public const int WorldWildlifeSoftCap = 1200;

        public static bool AllowWildBreeding(
            int localSameSpecies, int localPrey, int localPredators,
            bool isPredator, int worldWildlifeEstimate)
        {
            if (worldWildlifeEstimate >= WorldWildlifeSoftCap) return false;
            if (localSameSpecies >= MaxLocalSameSpecies) return false;
            if (isPredator)
            {
                if (localPredators >= MaxLocalPredators) return false;
                // Predators need sufficient local prey base (at least 2 prey per predator)
                // to sustain reproduction naturally.
                if (localPrey < Math.Max(2, localPredators * 2)) return false;
            }
            return true;
        }

        public static bool ShouldPredatorHunt(
            int predatorHpPct, int hungerPct, int localSameSpeciesPackSize, int localPreyCount)
        {
            // Well-fed predators do not needlessly slaughter local prey.
            if (hungerPct >= 75) return false;
            // Badly wounded solitary predator rests rather than fighting to the death.
            if (predatorHpPct < 35 && localSameSpeciesPackSize < 2) return false;
            // Avoid extirpating the very last prey animal when not starving.
            if (localPreyCount <= 1 && hungerPct >= 40) return false;
            return true;
        }

        // Natural herd migration trigger: non-predator wild animals drift to a calmer
        // adjacent region when local grazing is crowded or predators are nearby.
        public const int HerdCrowdingThreshold = 8;

        public static bool ShouldHerdMigrate(int localSameSpecies, int localPredators, bool isPredator)
        {
            if (isPredator) return false;
            return localSameSpecies >= HerdCrowdingThreshold || localPredators >= 2;
        }

        public static int ScoreMigrationRegion(int regionSameSpecies, int regionPredators)
        {
            return (regionPredators * 4) + regionSameSpecies;
        }

        // Coordinated pack flanking: when a packmate is already adjacent to the prey
        // on our side, step toward the opposite side of the target to encircle it.
        public static bool ComputeFlankTileCoords(
            int selfX, int selfY, int targetX, int targetY, int allyX, int allyY,
            out int flankX, out int flankY)
        {
            flankX = targetX;
            flankY = targetY;
            int adx = Math.Sign(allyX - targetX);
            int ady = Math.Sign(allyY - targetY);
            if (adx == 0 && ady == 0) return false;

            int sdx = Math.Sign(selfX - targetX);
            int sdy = Math.Sign(selfY - targetY);
            // Only flank when approaching from roughly the same side as the engaged packmate.
            if ((sdx * adx) + (sdy * ady) <= 0) return false;

            flankX = targetX - adx;
            flankY = targetY - ady;
            return flankX != selfX || flankY != selfY;
        }
    }

    internal static class WildlifeEcologyHooks
    {
        private static bool installed;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            harmony.CreateClassProcessor(typeof(WildBreedingBalancePatch)).Patch();
            harmony.CreateClassProcessor(typeof(PredatorHuntRestraintPatch)).Patch();
            harmony.CreateClassProcessor(typeof(HerdMigrationPatch)).Patch();
            harmony.CreateClassProcessor(typeof(PackFlankPatch)).Patch();
        }

        private static bool IsWildFauna(Actor a) =>
            a != null && a.isAlive() && a.isAnimal() && !a.isSapient() &&
            a.city == null && a.asset != null && !a.asset.civ && !a.asset.is_boat;

        private static bool IsPredator(Actor a) =>
            a != null && (a.hasSubspeciesTrait("diet_meat") || a.hasSubspeciesTrait("diet_cannibalism") ||
                          a.asset?.id == "wolf" || a.asset?.id == "bear" || a.asset?.id == "crocodile" ||
                          a.asset?.id == "hyena" || a.asset?.id == "snake");

        private static void CountLocalZoneFauna(Actor self, out int sameSpecies, out int prey, out int predators)
        {
            sameSpecies = prey = predators = 0;
            var tile = self?.current_tile;
            if (tile == null) return;

            int scanned = 0;
            foreach (var u in Finder.getUnitsFromChunk(tile, 1, 0f, false))
            {
                if (++scanned > 64) break;
                if (!IsWildFauna(u)) continue;
                if (u.asset == self.asset) sameSpecies++;
                if (IsPredator(u)) predators++;
                else prey++;
            }
        }

        [HarmonyPatch(typeof(BehAnimalBreedingTime), "execute", new[] { typeof(Actor) })]
        private static class WildBreedingBalancePatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Actor __0, ref BehResult __result)
            {
                if (!installed || !IsWildFauna(__0)) return true;
                try
                {
                    CountLocalZoneFauna(__0, out int same, out int prey, out int predators);
                    int totalUnits = World.world?.units != null ? World.world.units.Count : 0;
                    if (!EcologyRules.AllowWildBreeding(same, prey, predators, IsPredator(__0), totalUnits / 3))
                    {
                        WildlifeEcologyObservation.CountBreedingThrottled();
                        __result = BehResult.Stop;
                        return false;
                    }
                }
                catch (Exception) { }
                return true;
            }
        }

        [HarmonyPatch(typeof(BehFindMeatSource), "execute", new[] { typeof(Actor) })]
        private static class PredatorHuntRestraintPatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Actor __0, ref BehResult __result)
            {
                if (!installed || !IsWildFauna(__0)) return true;
                try
                {
                    int maxNut = Math.Max(1, __0.getMaxNutrition());
                    int hungerPct = (__0.getNutrition() * 100) / maxNut;
                    int maxHp = Math.Max(1, __0.getMaxHealth());
                    int hpPct = (__0.getHealth() * 100) / maxHp;
                    CountLocalZoneFauna(__0, out int same, out int prey, out _);
                    if (!EcologyRules.ShouldPredatorHunt(hpPct, hungerPct, same, prey))
                    {
                        WildlifeEcologyObservation.CountHuntRestrained();
                        __result = BehResult.Stop;
                        return false;
                    }
                }
                catch (Exception) { }
                return true;
            }
        }

        // Steer overcrowded or predator-pressured wild herds toward a calmer adjacent
        // native MapRegion on the same landmass (bounded to 4 neighbor regions).
        [HarmonyPatch(typeof(BehAnimalFindTile), "execute", new[] { typeof(Actor) })]
        private static class HerdMigrationPatch
        {
            private static void Postfix(Actor __0, bool __runOriginal)
            {
                if (!installed || !__runOriginal || !IsWildFauna(__0) || IsPredator(__0)) return;
                try
                {
                    var curRegion = __0.current_tile?.region;
                    var neighbours = curRegion?.neighbours;
                    if (neighbours == null || neighbours.Count == 0) return;

                    CountLocalZoneFauna(__0, out int same, out _, out int preds);
                    if (!EcologyRules.ShouldHerdMigrate(same, preds, false)) return;

                    int curPressure = EcologyRules.ScoreMigrationRegion(same, preds);
                    WorldTile bestTile = null;
                    int bestPressure = curPressure;
                    int checkedLand = 0;
                    int rawLimit = Math.Min(neighbours.Count, 16);

                    for (int i = 0; i < rawLimit && checkedLand < 4; i++)
                    {
                        var nr = neighbours[i];
                        if (nr == null || ReferenceEquals(nr.chunk, curRegion.chunk) || !ReferenceEquals(nr.island, curRegion.island))
                            continue;
                        checkedLand++;
                        var sample = nr.getRandomTile();
                        if (sample == null || sample.Type == null || !sample.Type.ground || sample.Type.liquid || sample.Type.block)
                            continue;
                        int nSame = 0, nPred = 0, scanned = 0;
                        foreach (var u in Finder.getUnitsFromChunk(sample, 0, 0f, false))
                        {
                            if (++scanned > 24) break;
                            if (!IsWildFauna(u)) continue;
                            if (u.asset == __0.asset) nSame++;
                            if (IsPredator(u)) nPred++;
                        }
                        int p = EcologyRules.ScoreMigrationRegion(nSame, nPred);
                        if (p < bestPressure)
                        {
                            bestPressure = p;
                            bestTile = sample;
                        }
                    }

                    if (bestTile != null)
                    {
                        __0.beh_tile_target = bestTile;
                        WildlifeEcologyObservation.CountHerdMigration();
                    }
                }
                catch (Exception) { }
            }
        }

        // Coordinated wild pack flanking: if a same-species packmate is already close to
        // our target on the same side, steer toward the opposite flank tile.
        [HarmonyPatch(typeof(BehFightCheckEnemyIsOk), "execute", new[] { typeof(Actor) })]
        private static class PackFlankPatch
        {
            [HarmonyPriority(Priority.Low)]
            private static void Postfix(Actor __0, bool __runOriginal, BehResult __result)
            {
                if (!installed || !__runOriginal || __result != BehResult.Continue || !IsWildFauna(__0) || !IsPredator(__0)) return;
                try
                {
                    if (!__0.has_attack_target || !(__0.attack_target is Actor target) || !target.isAlive())
                        return;
                    var selfTile = __0.current_tile;
                    var targetTile = target.current_tile;
                    if (selfTile == null || targetTile == null) return;
                    if (Toolbox.SquaredDistTile(selfTile, targetTile) <= 2) return;

                    Actor engagedAlly = null;
                    int scanned = 0;
                    foreach (var u in Finder.getUnitsFromChunk(targetTile, 1, 0f, false))
                    {
                        if (++scanned > 256) break;
                        if (u == null || ReferenceEquals(u, __0) || u.asset != __0.asset || !u.isAlive())
                            continue;
                        if (ReferenceEquals(u.attack_target, target) && u.current_tile != null &&
                            Toolbox.SquaredDistTile(u.current_tile, targetTile) <= 4)
                        {
                            engagedAlly = u;
                            break;
                        }
                    }
                    if (engagedAlly == null) return;

                    if (!EcologyRules.ComputeFlankTileCoords(
                        selfTile.x, selfTile.y, targetTile.x, targetTile.y,
                        engagedAlly.current_tile.x, engagedAlly.current_tile.y,
                        out int fx, out int fy))
                        return;

                    var flankTile = World.world?.GetTile(fx, fy);
                    if (flankTile == null || flankTile.Type == null || !flankTile.Type.ground ||
                        flankTile.Type.liquid || flankTile.Type.block)
                        return;
                    if (!ReferenceEquals(flankTile.region?.island, selfTile.region?.island))
                        return;

                    __0.goTo(flankTile, false, false, false, 0);
                    WildlifeEcologyObservation.CountPackFlank();
                }
                catch (Exception) { }
            }
        }
    }
}

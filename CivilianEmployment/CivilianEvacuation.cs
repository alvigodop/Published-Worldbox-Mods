using System;
using System.Collections.Generic;

namespace DivineDynasties.CivilianEmployment
{
    public readonly struct RefugeOption
    {
        public readonly long CityId;
        public readonly int FreeHousing;
        public readonly int FoodTotal;
        public readonly int DistanceSq;
        public readonly bool UnderCapture;
        public readonly bool Burning;

        public RefugeOption(long cityId, int freeHousing, int foodTotal, int distanceSq, bool underCapture, bool burning)
        {
            CityId = cityId;
            FreeHousing = freeHousing;
            FoodTotal = foodTotal;
            DistanceSq = distanceSq;
            UnderCapture = underCapture;
            Burning = burning;
        }
    }

    public readonly struct DepartureRecord
    {
        public readonly long ActorId;
        public readonly long FromCityId;
        public readonly long ToCityId;
        public readonly string Reason;
        public readonly double WorldTime;

        public DepartureRecord(long actorId, long fromCityId, long toCityId, string reason, double worldTime)
        {
            ActorId = actorId;
            FromCityId = fromCityId;
            ToCityId = toCityId;
            Reason = reason;
            WorldTime = worldTime;
        }
    }

    // Read-only departure-reason ring buffer exposed for Companion/Observatory so
    // historical intelligence can surface authoritative migration/evacuation causes
    // without duplicating native history.
    public static class CivilianMovementObservation
    {
        private const int Capacity = 128;
        private static readonly List<DepartureRecord> records = new List<DepartureRecord>(Capacity);
        private static MapStats epoch;

        internal static void Record(long actorId, long fromCityId, long toCityId, string reason, double worldTime)
        {
            var cur = World.world?.map_stats;
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                records.Clear();
            }
            if (actorId <= 0 || fromCityId <= 0 || toCityId <= 0 || string.IsNullOrEmpty(reason))
                return;
            if (records.Count >= Capacity)
                records.RemoveAt(0);
            records.Add(new DepartureRecord(actorId, fromCityId, toCityId, reason, worldTime));
        }

        public static bool TryGetLatestReason(long actorId, out long fromCityId, out long toCityId,
            out string reason, out double worldTime)
        {
            fromCityId = toCityId = 0;
            reason = null;
            worldTime = 0;
            if (!ReferenceEquals(World.world?.map_stats, epoch))
                return false;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                if (records[i].ActorId != actorId) continue;
                fromCityId = records[i].FromCityId;
                toCityId = records[i].ToCityId;
                reason = records[i].Reason;
                worldTime = records[i].WorldTime;
                return true;
            }
            return false;
        }

        public static int RecentCount => ReferenceEquals(World.world?.map_stats, epoch) ? records.Count : 0;
    }

    // Pure wartime/disaster evacuation policy + bounded runtime evacuation pass.
    // Routes vulnerable non-combatants (and their nearby partner/children) to a
    // safe same-kingdom settlement during siege, major fire, or acute famine.
    public static class CivilianEvacuation
    {
        public const int SevereFireThreshold = 4;
        public const int StarvationPopMin = 6;

        public static bool IsCityInDanger(bool underCapture, int activeFires, int foodTotal, int population)
        {
            if (underCapture) return true;
            if (activeFires >= SevereFireThreshold) return true;
            if (foodTotal <= 0 && population >= StarvationPopMin) return true;
            return false;
        }

        // Priority score for who should evacuate first: wounded/low-HP, children/elders,
        // or parents/partners before unattached healthy workers.
        public static int EvacuationPriority(bool isChild, bool isElder, bool isWounded, bool hasFamilyOrPartner)
        {
            int score = 1;
            if (isWounded) score += 4;
            if (isChild) score += 3;
            if (isElder) score += 2;
            if (hasFamilyOrPartner) score += 1;
            return score;
        }

        public static long ChooseRefuge(IReadOnlyList<RefugeOption> options)
        {
            if (options == null || options.Count == 0) return 0;
            long bestId = 0;
            int bestFood = -1;
            int bestDist = int.MaxValue;
            int bestHousing = -1;

            for (int i = 0; i < options.Count; i++)
            {
                var o = options[i];
                if (o.CityId <= 0 || o.UnderCapture || o.Burning || o.FreeHousing <= 0)
                    continue;
                int hasFood = o.FoodTotal > 0 ? 1 : 0;
                bool better = hasFood > bestFood
                    || (hasFood == bestFood && o.DistanceSq < bestDist)
                    || (hasFood == bestFood && o.DistanceSq == bestDist && o.FreeHousing > bestHousing)
                    || (hasFood == bestFood && o.DistanceSq == bestDist && o.FreeHousing == bestHousing && o.CityId < bestId);
                if (better)
                {
                    bestId = o.CityId;
                    bestFood = hasFood;
                    bestDist = o.DistanceSq;
                    bestHousing = o.FreeHousing;
                }
            }
            return bestId;
        }

        // Bounded evacuation step called from NativeResidentMigration when a sampled
        // city is in genuine danger. Reuses native joinCity/goTo without forcing combat.
        internal static bool TryEvacuateOneHousehold(MapBox world, City endangered)
        {
            if (world == null || endangered?.data == null || !endangered.isAlive() || endangered.kingdom == null)
                return false;
            if (!IsCityInDanger(endangered.isGettingCaptured(), endangered.tasks.fire,
                endangered.countFoodTotal(), endangered.getPopulationPeople()))
                return false;

            var homeTile = endangered.getTile();
            var homeIsland = homeTile?.region?.island;
            if (homeTile == null || homeIsland == null) return false;

            var options = new List<RefugeOption>();
            var citiesById = new Dictionary<long, City>();
            foreach (var c in endangered.kingdom.getCities())
            {
                if (c == null || !c.isAlive() || ReferenceEquals(c, endangered) || c.status.housing_free <= 0)
                    continue;
                var ct = c.getTile();
                if (ct?.region?.island == null || !ReferenceEquals(ct.region.island, homeIsland))
                    continue;
                if (!NativeResidentDestination.Walkable(ct)) continue;
                int dx = ct.x - homeTile.x, dy = ct.y - homeTile.y;
                options.Add(new RefugeOption(c.getID(), c.status.housing_free, c.countFoodTotal(),
                    dx * dx + dy * dy, c.isGettingCaptured(), c.tasks.fire >= SevereFireThreshold));
                citiesById[c.getID()] = c;
            }

            long refugeId = ChooseRefuge(options);
            if (refugeId <= 0 || !citiesById.TryGetValue(refugeId, out var refuge))
                return false;
            var refugeTile = refuge.getTile();
            if (refugeTile == null || !homeTile.reachableFrom(refugeTile))
                return false;

            // Sample up to 12 non-combatants and pick highest-priority evacuee.
            var units = endangered.units;
            if (units == null || units.Count == 0) return false;
            Actor chosen = null;
            int bestPrio = -1;
            int limit = Math.Min(units.Count, 12);
            for (int i = 0; i < limit; i++)
            {
                var a = units[i];
                if (!EvacEligible(a, endangered) || !refuge.isPossibleToJoin(a)) continue;
                bool wounded = a.getHealth() < a.getMaxHealth();
                bool elder = a.getAge() >= 55;
                bool family = a.lover != null || a.family != null;
                int prio = EvacuationPriority(!a.isAdult(), elder, wounded, family);
                if (prio > bestPrio) { bestPrio = prio; chosen = a; }
            }
            if (chosen == null) return false;

            double now = world.getCurWorldTime();
            if (!RelocateEvacuee(chosen, endangered, refuge, refugeTile, now))
                return false;

            // Keep partner together when also eligible in the same endangered city.
            var partner = chosen.lover;
            if (partner != null && EvacEligible(partner, endangered) && refuge.status.housing_free > 0 &&
                refuge.isPossibleToJoin(partner))
            {
                RelocateEvacuee(partner, endangered, refuge, refugeTile, now);
            }
            return true;
        }

        private static bool EvacEligible(Actor a, City home) =>
            a?.data != null && a.isAlive() && ReferenceEquals(a.city, home) && a.isSapient() &&
            !a.isWarrior() && !a.isKing() && !a.isCityLeader() && !a.isArmyGroupLeader() &&
            !a.isFavorite() && !a.is_inside_boat && !a.isFlying() && !a.is_immovable && !a.is_unconscious &&
            a.current_tile != null && NativeResidentDestination.Walkable(a.current_tile);

        private static bool RelocateEvacuee(Actor a, City from, City to, WorldTile goal, double now)
        {
            if (a.goTo(goal, false, false, false, 0) != ai.ExecuteEvent.True)
                return false;
            a.joinCity(to);
            CivilianMovementObservation.Record(a.getID(), from.getID(), to.getID(), "evacuation", now);
            return true;
        }
    }
}

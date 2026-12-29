using System;
using System.Collections.Generic;
using life.taxi;

namespace DivineDynasties.CivilianEmployment
{
    public readonly struct OverseasOption
    {
        public readonly long CityId;
        public readonly int FreeHousing;
        public readonly bool HasOpenWork;
        public readonly int DistanceSq;

        public OverseasOption(long cityId, int freeHousing, bool hasOpenWork, int distanceSq)
        {
            CityId = cityId;
            FreeHousing = freeHousing;
            HasOpenWork = hasOpenWork;
            DistanceSq = distanceSq;
        }
    }

    // Bounded civilian overseas migration composing build-719's native TaxiManager
    // and Maritime Society's existing passenger-council transport flow.
    // Never teleports citizens: transfers city membership only after the citizen
    // physically disembarks at the destination island.
    public static class OverseasMigration
    {
        public const int MaxPendingPassengers = 8;
        public const double FerryTimeout = 180.0;

        public static bool ShouldRequestFerry(
            int homePressure, bool homeHasTransportBoats, bool realmAtWar,
            bool homeUnderCapture, int pendingCount)
        {
            if (homePressure <= 0 || !homeHasTransportBoats || realmAtWar || homeUnderCapture)
                return false;
            return pendingCount >= 0 && pendingCount < MaxPendingPassengers;
        }

        public static long ChooseOverseasDestination(IReadOnlyList<OverseasOption> options)
        {
            if (options == null || options.Count == 0) return 0;
            long bestId = 0;
            int bestHousing = 0;
            bool bestWork = false;
            int bestDist = int.MaxValue;

            for (int i = 0; i < options.Count; i++)
            {
                var o = options[i];
                if (o.CityId <= 0 || o.FreeHousing <= 0) continue;
                bool better = o.FreeHousing > bestHousing
                    || (o.FreeHousing == bestHousing && o.HasOpenWork && !bestWork)
                    || (o.FreeHousing == bestHousing && o.HasOpenWork == bestWork && o.DistanceSq < bestDist)
                    || (o.FreeHousing == bestHousing && o.HasOpenWork == bestWork && o.DistanceSq == bestDist && o.CityId < bestId);
                if (better)
                {
                    bestId = o.CityId;
                    bestHousing = o.FreeHousing;
                    bestWork = o.HasOpenWork;
                    bestDist = o.DistanceSq;
                }
            }
            return bestId;
        }

        private sealed class PendingVoyage
        {
            internal long ActorId;
            internal Actor Actor;
            internal City Home;
            internal City Target;
            internal WorldTile GoalTile;
            internal double Started;
            internal bool BoardedOnce;
        }

        private static readonly List<PendingVoyage> pending = new List<PendingVoyage>(MaxPendingPassengers);
        private static MapStats epoch;

        internal static void Sweep(MapBox world)
        {
            if (world?.map_stats == null) return;
            if (!ReferenceEquals(world.map_stats, epoch))
            {
                epoch = world.map_stats;
                pending.Clear();
                return;
            }
            double now = world.getCurWorldTime();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i];
                if (p.Actor == null || !p.Actor.isAlive() || p.Home == null || !p.Home.isAlive() ||
                    p.Target == null || !p.Target.isAlive() ||
                    !ReferenceEquals(p.Actor.kingdom, p.Target.kingdom) ||
                    now - p.Started > FerryTimeout)
                {
                    pending.RemoveAt(i);
                    continue;
                }
                if (p.Actor.is_inside_boat)
                {
                    p.BoardedOnce = true;
                    continue;
                }
                // Complete city transfer ONLY after physically disembarking on the target island/city.
                var curTile = p.Actor.current_tile;
                if (p.BoardedOnce && curTile != null &&
                    ReferenceEquals(curTile.region?.island, p.GoalTile?.region?.island) &&
                    p.Target.hasFreeHouseSlots() && p.Target.isPossibleToJoin(p.Actor))
                {
                    p.Actor.joinCity(p.Target);
                    CivilianMovementObservation.Record(p.ActorId, p.Home.getID(), p.Target.getID(),
                        "overseas_migration", now);
                    pending.RemoveAt(i);
                }
            }
        }

        internal static bool TryDispatch(MapBox world, City home, Actor migrant)
        {
            Sweep(world);
            if (world == null || home?.kingdom == null || migrant == null) return false;
            if (!NativeResidentAdmission.SafeResident(migrant, home) || !NativeResidentAdmission.Idle(migrant))
                return false;
            int pressure = Math.Max(0, home.getPopulationPeople() - home.getPopulationMaximum());
            if (!ShouldRequestFerry(pressure, home.hasTransportBoats(), world.wars.hasWars(home.kingdom),
                home.isGettingCaptured(), pending.Count))
                return false;
            if (TaxiManager.getRequestForActor(migrant) != null)
                return false;

            var startTile = migrant.current_tile;
            var startIsland = startTile?.region?.island;
            if (startTile == null || startIsland == null) return false;

            var options = new List<OverseasOption>();
            var targets = new Dictionary<long, Tuple<City, WorldTile>>();
            foreach (var c in home.kingdom.getCities())
            {
                if (c == null || !c.isAlive() || ReferenceEquals(c, home) || c.isGettingCaptured() ||
                    !c.hasFreeHouseSlots() || !c.isPossibleToJoin(migrant))
                    continue;
                var ct = c.getTile();
                if (ct?.region?.island == null || ReferenceEquals(ct.region.island, startIsland))
                    continue; // Overseas migration is strictly cross-island.
                if (!NativeResidentDestination.Walkable(ct)) continue;
                int dx = ct.x - startTile.x, dy = ct.y - startTile.y;
                options.Add(new OverseasOption(c.getID(), c.status.housing_free,
                    NativeResidentDestination.HasOpenOrdinaryWork(c), dx * dx + dy * dy));
                targets[c.getID()] = Tuple.Create(c, ct);
            }

            long targetId = ChooseOverseasDestination(options);
            if (targetId <= 0 || !targets.TryGetValue(targetId, out var pair))
                return false;

            TaxiManager.newRequest(migrant, pair.Item2);
            var req = TaxiManager.getRequestForActor(migrant);
            if (req == null) return false;

            double now = world.getCurWorldTime();
            pending.Add(new PendingVoyage
            {
                ActorId = migrant.getID(), Actor = migrant, Home = home,
                Target = pair.Item1, GoalTile = pair.Item2, Started = now
            });

            // Family/social cohesion: invite eligible idle partner in the same city onto the same ferry.
            var partner = migrant.lover;
            if (partner != null && pending.Count < MaxPendingPassengers &&
                NativeResidentAdmission.SafeResident(partner, home) &&
                NativeResidentAdmission.Idle(partner) &&
                TaxiManager.getRequestForActor(partner) == null &&
                pair.Item1.isPossibleToJoin(partner))
            {
                if (req.addActor(partner))
                {
                    pending.Add(new PendingVoyage
                    {
                        ActorId = partner.getID(), Actor = partner, Home = home,
                        Target = pair.Item1, GoalTile = pair.Item2, Started = now
                    });
                }
            }
            return true;
        }
    }
}

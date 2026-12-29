using System;
using System.Collections.Generic;

namespace DivineDynasties.CivilianEmployment
{
    // Local-only destination lookup. The caller uses this only on a throttled
    // admission tick, and owns native task/route handover separately.
    internal static class NativeResidentDestination
    {
        const int Radius=12, MaxCities=4;
        internal static bool Walkable(WorldTile t) =>
            t?.Type!=null && t.Type.ground && !t.Type.liquid && !t.Type.block &&
            !t.world_edge && !t.isTemporaryFrozen() && !t.isOnFire();

        internal static bool TryChoose(MapBox world, Actor actor, out City city, out WorldTile goal)
        {
            city=null; goal=null;
            var start=actor?.current_tile;
            var home=actor?.city;
            if (world==null || home?.data==null || !Walkable(start) ||
                !ReferenceEquals(start.zone?.city,home) || start.region?.island==null) return false;
            var closest=new Dictionary<City,WorldTile>(MaxCities);
            // Increasing square rings avoid selecting a farther town just because its ID is lower.
            for (int r=1;r<=Radius;++r)
                for(int y=Math.Max(0,start.y-r);y<=Math.Min(MapBox.height-1,start.y+r);++y)
                    for(int x=Math.Max(0,start.x-r);x<=Math.Min(MapBox.width-1,start.x+r);++x)
                    {
                        int dx=Math.Abs(x-start.x),dy=Math.Abs(y-start.y);
                        int cost=dx*dx+dy*dy;
                        if (Math.Max(dx,dy)!=r || cost<9 || cost>Radius*Radius) continue;
                        var t=world.GetTile(x,y);
                        var target=t?.zone?.city;
                        if (target==null || ReferenceEquals(target,home) || !ReferenceEquals(target.kingdom,home.kingdom) ||
                            !Walkable(t) || t.building!=null || !ReferenceEquals(t.region?.island,start.region.island))
                            continue;
                        if (closest.TryGetValue(target,out var prior))
                        {
                            if (cost>=Cost(start,prior)) continue;
                            closest[target]=t;
                        }
                        else if (closest.Count<MaxCities)
                            closest.Add(target,t);
                    }
            var eligible=new List<ResidentDispatchPreference.Candidate>(closest.Count);
            foreach (var pair in closest)
            {
                var to=pair.Key; var tile=pair.Value;
                if (!NativeResidentAdmission.Read(world,actor,to,out var from,out var pressure,out var vacancy) ||
                    !start.reachableFrom(tile)) continue;
                eligible.Add(new ResidentDispatchPreference.Candidate {
                    Actor=actor.getID(), Home=from.getID(), Destination=to.getID(),
                    Realm=from.kingdom.getID(), DestinationRealm=to.kingdom.getID(),
                    Pressure=pressure, VacantHomes=vacancy, PathCost=Cost(start,tile),
                    HasOpenOrdinaryWork=HasOpenOrdinaryWork(to),
                    IdleCivilian=true, SameLandmass=true, NativeRoute=true, Protected=false, AlreadyInTransit=false
                });
            }
            var winner=ResidentDispatchPreference.Choose(eligible);
            if (winner==null) return false;
            foreach (var pair in closest)
                if (pair.Key.getID()==winner.Destination) {city=pair.Key;goal=pair.Value;return true;}
            return false;
        }

        // Consult only the already-populated native board. This is a preference
        // for otherwise eligible housing, not a job assignment or a reservation.
        internal static bool HasOpenOrdinaryWork(City city)
        {
            var board = city.jobs;
            var library = AssetManager.citizen_job_library;
            if (board == null || library?.list_priority_normal == null ||
                library.list_priority_high == null || library.list_priority_high_food == null)
                return false;

            bool Open(CitizenJobAsset role, string id)
            {
                return role?.id == id && role.common_job && !role.only_leaders &&
                    role.should_be_assigned == null && role.unit_job_default == id &&
                    library.list_priority_normal.Contains(role) && !library.list_priority_high.Contains(role) &&
                    !library.list_priority_high_food.Contains(role) && board.hasJob(role) &&
                    NativeVacancyPriority.Vacancies(board.countCurrentJobs(role), board.countOccupied(role)) > 0;
            }

            return Open(CitizenJobLibrary.farmer, "farmer") ||
                Open(CitizenJobLibrary.woodcutter, "woodcutter") ||
                Open(CitizenJobLibrary.miner, "miner") ||
                Open(CitizenJobLibrary.miner_deposit, "miner_deposit") ||
                Open(CitizenJobLibrary.manure_cleaner, "manure_cleaner");
        }

        static int Cost(WorldTile start,WorldTile to)
        {
            int dx=start.x-to.x,dy=start.y-to.y;
            return dx*dx+dy*dy;
        }
    }
}

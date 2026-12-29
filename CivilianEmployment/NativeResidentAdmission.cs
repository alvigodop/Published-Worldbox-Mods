using System;

namespace DivineDynasties.CivilianEmployment
{
    // Read-only source/destination facts for a bounded resident dispatcher.
    internal static class NativeResidentAdmission
    {
        internal static bool Read(MapBox world, Actor actor, City to, out City from,
            out int pressure, out int vacancy)
        {
            from=actor?.city;
            pressure=vacancy=0;
            if (world?.map_stats==null || !ReferenceEquals(World.world,world) ||
                !SafeResident(actor,from) || !Idle(actor) || !ExactCity(world,from) ||
                !ExactCity(world,to) || ReferenceEquals(from,to) ||
                !ReferenceEquals(actor.kingdom,from.kingdom) || !ReferenceEquals(to.kingdom,from.kingdom) ||
                actor.getID()<=0 || !ReferenceEquals(world.units.get(actor.getID()),actor) ||
                from.isGettingCaptured() || to.isGettingCaptured() || world.wars.hasWars(from.kingdom))
                return false;
            if (from.status.housing_total<=0 || from.getPopulationMaximum()<=0 ||
                to.status.housing_total<=0 || to.getPopulationMaximum()<=0 ||
                !to.hasFreeHouseSlots() || !to.isPossibleToJoin(actor)) return false;
            pressure=Math.Max(0,from.getPopulationPeople()-from.getPopulationMaximum());
            vacancy=Math.Min(to.status.housing_free,to.getPopulationMaximum()-to.getPopulationPeople());
            return pressure>0 && vacancy>0 && ReferenceEquals(actor.current_tile?.zone?.city,from);
        }

        static bool ExactCity(MapBox world,City city) => city?.data!=null &&
            city.getID()>0 && ReferenceEquals(world.cities.get(city.getID()),city) &&
            city.isAlive() && city.kingdom?.data!=null && city.kingdom.isAlive();

        internal static bool SafeResident(Actor actor, City home) =>
            actor?.data!=null && home!=null && actor.isAlive() && actor.isAdult() &&
            actor.isSapient() && actor.asset!=null && actor.asset.has_ai_system &&
            !actor.asset.is_boat && actor.army==null && !actor.isWarrior() &&
            !actor.isKing() && !actor.isCityLeader() && !actor.isArmyGroupLeader() && !actor.isFavorite() &&
            !actor.is_inside_building && !actor.is_inside_boat && !actor.isFlying() &&
            !actor.has_attack_target && !actor.is_immovable && !actor.is_unconscious &&
            !actor._has_status_possessed && !actor.hasStatus("burning") && actor.current_tile?.isOnFire()==false;

        internal static bool Idle(Actor actor) => actor.ai!=null && !actor.hasTask() &&
            !actor.isUsingPath() && !actor.is_moving && actor.tile_target==null &&
            actor.timer_action<=0f && String.IsNullOrEmpty(actor.ai._scheduled_task_id);
    }
}

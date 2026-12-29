using System;
using HarmonyLib;

namespace DivineDynasties.CivilianEmployment
{
    // Runs after the native city loop. Idle admission never enumerates the whole
    // world, starts at most one journey, and leaves the existing job owner alone.
    internal static class NativeResidentMigration
    {
        const string Owner="driftai.worldbox.civilian-employment.resident-migration";
        static MapBox previousWorld;
        static MapStats previousEpoch;
        static double lastTime, nextProbe;
        static int cityCursor, residentCursor;
        static bool disabled;
        internal static string Status {get;private set;}="not attempted";

        internal static bool Bind()
        {
            var target=AccessTools.DeclaredMethod(typeof(CityManager),"update",new[]{typeof(float)});
            if(target==null || target.IsStatic || target.ReturnType!=typeof(void)) {
                Status="unsupported native city update";
                return false;
            }
            var h=new Harmony(Owner);
            if(!NativeResidentJourney.Bind(h)) {
                Status="native route observer unavailable";
                return false;
            }
            try {
                var postfix=new HarmonyMethod(typeof(NativeResidentMigration),nameof(AfterCities)) {priority=Priority.Last};
                h.Patch(target,postfix:postfix);
                Status="bound";
                return true;
            } catch(Exception ex) {
                h.UnpatchSelf();
                Status="native city update patch failed: "+ex.GetType().Name;
                return false;
            }
        }

        static void AfterCities(CityManager __instance,bool __runOriginal)
        {
            if(disabled || !__runOriginal || Config.paused || !Config.game_loaded || SmoothLoader.isLoading()) return;
            try {
                var world=World.world;
                if(world?.map_stats==null || !ReferenceEquals(world.cities,__instance)) return;
                var now=world.getCurWorldTime();
                if(Double.IsNaN(now) || Double.IsInfinity(now)) return;
                NativeResidentJourney.Sweep(world);
                if (CivilianEmploymentMod.OverseasMigrationOn)
                    OverseasMigration.Sweep(world);
                if(!ReferenceEquals(world,previousWorld) || !ReferenceEquals(world.map_stats,previousEpoch) || now<lastTime)
                {
                    previousWorld=world; previousEpoch=world.map_stats;
                    cityCursor=residentCursor=0; nextProbe=now+2.0;
                }
                lastTime=now;
                if(NativeResidentJourney.Busy || now<nextProbe) return;
                nextProbe=now+2.0;
                var towns=__instance.list;
                if(towns==null || towns.Count<2) return;
                for(int i=0;i<2;++i)
                {
                    if(cityCursor>=towns.Count) cityCursor=0;
                    var city=towns[cityCursor++];
                    if(city?.data==null || !city.isAlive() || city.kingdom?.data==null) continue;
                    if(CivilianEmploymentMod.EvacuationOn && CivilianEvacuation.TryEvacuateOneHousehold(world, city))
                    {
                        nextProbe=now+4.0;
                        return;
                    }
                    if(city.status.housing_total<=0 || city.getPopulationPeople()<=city.getPopulationMaximum()) continue;
                    var residents=city.units;
                    if(residents==null || residents.Count==0) continue;
                    int viable=0;
                    // Up to eight resident reads and two local destination searches per sampled city.
                    for(int j=0;j<Math.Min(residents.Count,8);++j)
                    {
                        if(residentCursor>=residents.Count) residentCursor=0;
                        var actor=residents[residentCursor++];
                        if(!NativeResidentAdmission.SafeResident(actor,city) || !NativeResidentAdmission.Idle(actor))
                            continue;
                        if(++viable>2) break;
                        if(NativeResidentDestination.TryChoose(world,actor,out var target,out var goal) &&
                            NativeResidentJourney.Begin(world,actor,target,goal))
                        {nextProbe=now+8.0;return;}
                        if(CivilianEmploymentMod.OverseasMigrationOn && OverseasMigration.TryDispatch(world, city, actor))
                        {nextProbe=now+8.0;return;}
                    }
                }
            } catch(Exception ex) {
                disabled=true;
                Status="disabled after dispatch observer error: "+ex.GetType().Name;
            }
        }
    }
}

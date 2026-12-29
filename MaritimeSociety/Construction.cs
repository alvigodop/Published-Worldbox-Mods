using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        sealed class BuildWork
        {
            internal City City; internal CityData Data;internal Actor Builder;internal Journey Journey;
            internal VesselClass Kind;internal string Channel;internal WorldTile Site;
            internal ActorAsset NativeAsset;internal ConstructionCost Cost,Extra;
            internal int Started=-1,Work;internal bool Qualified;
        }
        static readonly Dictionary<long,BuildWork> builds=new Dictionary<long,BuildWork>();
        static BuildWork scopedNativeBuild;
        static int cityCursor;
        static string BuildKey(VesselClass kind,string channel)=>"next_build_"+kind+"_"+channel;
        static void ResetConstruction(){builds.Clear();scopedNativeBuild=null;cityCursor=0;}
        static ConstructionCost Cost(VesselClass kind) => new ConstructionCost(MaritimeRules.Timber(kind),0,MaritimeRules.Metal(kind),0);
        static ConstructionCost Extra(VesselClass kind,ConstructionCost native) => new ConstructionCost(
            Math.Max(0,MaritimeRules.Timber(kind)-(native?.wood??0)),0,Math.Max(0,MaritimeRules.Metal(kind)-(native?.common_metals??0)),0);
        static ConstructionCost Sum(ConstructionCost a,ConstructionCost b)=>new ConstructionCost(
            (a?.wood??0)+(b?.wood??0),(a?.stone??0)+(b?.stone??0),
            (a?.common_metals??0)+(b?.common_metals??0),(a?.gold??0)+(b?.gold??0));
        static bool IsZero(ConstructionCost c)=>c==null||c.wood==0&&c.stone==0&&c.common_metals==0&&c.gold==0;
        static readonly VesselClass[] vesselClasses=(VesselClass[])Enum.GetValues(typeof(VesselClass));
        static bool HasCaptainCredential(Actor a)=>vesselClasses.Any(k=>a.hasTrait(CaptainTrait(k)));
        // Credentialing is not an order. A safe resident can be nominated during
        // ordinary civilian activity; taking a job still requires native Idle.
        static bool CredentialAvailable(City city,Actor a)=>SameRealm(a,city)&&ReadLong(Native.Data(a),"assigned")==0&&
            nativeSafeResident(a,city)&&!journeys.ContainsKey(a.getID());
        static bool Available(City city,Actor a)=>CredentialAvailable(city,a)&&nativeIdle(a);
        static bool QualifiedWaiting(City city,VesselClass kind) => residents.TryGetValue(city.getID(),out var list)&&
            list.Any(a=>CredentialAvailable(city,a)&&a.hasTrait(CaptainTrait(kind)));
        static int MaritimeEmployed(List<Actor> list)=>list.Count(a=>Current(a)&&
            (ReadLong(Native.Data(a),"assigned")>0||journeys.ContainsKey(a.getID())));
        static bool NominateWaiting(City city,VesselClass kind)
        {
            if(!ExactCity(city)||!residents.TryGetValue(city.getID(),out var list))return false;
            var realm=Native.Realm(city);int wage=CaptainWage(realm);
            if(wage<=0||Spendable(realm)<wage||MaritimeEmployed(list)>=MaritimeRules.LaborBudget(city.getPopulationPeople()))return false;
            var authority=AppointingAuthority(city,kind);if(!Current(authority))return false;
            var selected=list.Where(a=>CredentialAvailable(city,a)&&!HasCaptainCredential(a)&&
                MaritimeRules.AcceptsWork(wage,true,ReadInt(Native.Data(a),"xp"),a.money,0))
                .OrderByDescending(a=>MaritimeRules.Preference(a.level,ReadInt(Native.Data(a),"xp"),false,a.getHappinessPercent(),a.money,0)
                    +(a.hasTrait(CrewTrait)?30:0)+(Native.Data(authority).family>0&&Native.Data(authority).family==Native.Data(a).family?12:0))
                .ThenBy(a=>a.getID()).FirstOrDefault();
            if(selected==null||!selected.addTrait(CaptainTrait(kind),false))return false;
            Write(Native.Data(selected),"appointed_by",authority.getID());
            Debug.Log("[MaritimeSociety] Qualified waiting "+kind+" captain="+selected.getID()+" authority="+authority.getID());
            return true;
        }
        static bool BuildAllowed(City c,VesselClass kind)
        {
            if(!ExactCity(c))return false;
            var realm=Native.Realm(c);int builder=BuilderWage(realm),captain=CaptainWage(realm),crew=CrewWage(realm);
            if(builder<=0||captain<=0||MaritimeRules.Crew(kind)>0&&crew<=0||
                Spendable(realm)<builder+captain+MaritimeRules.Crew(kind)*crew)return false;
            if(!residents.TryGetValue(c.getID(),out var list))return false;
            int employed=MaritimeEmployed(list);
            return builds.ContainsKey(c.getID())||employed<MaritimeRules.LaborBudget(c.getPopulationPeople());
        }
        static bool CommissionNeeded(City city,VesselClass kind,bool qualified)
        {
            // Counts are refreshed by the existing fleet scan and an accepted
            // construction is indexed synchronously, before another yard can admit.
            if(!fleetReady)return false;
            int localKind=0,localVacant=0,seats=0;
            if(homeFleet.TryGetValue(city.getID(),out var local))foreach(var s in local){
                if(!Current(s.Actor)||s.Pirate)continue;
                seats+=MaritimeRules.VesselSeats(s.Kind);
                if(s.Kind!=kind)continue;
                localKind++;
                if(!ValidOfficer(s,ActorBy(s.Captain),true))localVacant++;
            }
            int i=(int)kind;
            return MaritimeRules.CanCommission(kind,city.getPopulationPeople(),localKind,localVacant,seats,
                worldHulls[i],worldVacant[i],qualified,FleetPolicy(Native.Realm(city)));
        }
        static BuildWork PrepareBuild(City city,VesselClass kind,string channel,WorldTile site,ActorAsset native=null)
        {
            if(!Ready||!EnsureEpoch()||!ExactCity(city)||site==null)return null;
            long cityId=city.getID();
            // Existing per-channel cooldown also throttles a denied demand review.
            // Do not make every dock tick re-scan labor or query parliament.
            bool ongoing=builds.ContainsKey(cityId);
            string key=BuildKey(kind,channel);
            if(!ongoing&&Now<ReadInt(city.data,key))return null;
            if(!BuildAllowed(city,kind)){
                if(!ongoing)Write(city.data,key,Now+12);
                return null;
            }
            if(builds.TryGetValue(cityId,out var existing)) {
                if(!ReferenceEquals(existing.City,city)||!ReferenceEquals(existing.Data,city.data)||!Current(existing.Builder)||
                    !ReferenceEquals(Native.Data(existing.Builder),existing.Journey.Data)||!journeys.TryGetValue(existing.Builder.getID(),out var trip)||
                    !ReferenceEquals(trip,existing.Journey)||!existing.Builder.isTask(WorkTask)){
                    if(existing.Journey!=null)EndJourney(existing.Journey,true);builds.Remove(cityId);
                } else {
                    // One yard per city: do not preempt a different requested class.
                    if(existing.Kind!=kind||existing.Channel!=channel)return null;
                    // OceanBox can relocate its launch port as native city territories change.
                    // Do not leave an arrived worker indefinitely attached to the former shore.
                    // A relocated build earns its full work again and still pays the exact material cost.
                    if(Distance(existing.Site,site)>4||!Walkable(existing.Site)||
                        !ReferenceEquals(existing.Site?.zone?.city,city)){
                        EndJourney(existing.Journey,true);builds.Remove(cityId);
                        Debug.Log("[MaritimeSociety] Replanned "+kind+" yard city="+cityId+" old="+existing.Site?.x+","+existing.Site?.y+" new="+site.x+","+site.y);
                    }else{
                        if(!CommissionNeeded(city,kind,existing.Qualified||QualifiedWaiting(city,kind))){
                            EndJourney(existing.Journey,true);builds.Remove(cityId);return null;
                        }
                        if(!existing.Journey.Arrived||Distance(existing.Builder.current_tile,existing.Site)>1||
                            !SameRealm(existing.Builder,city)||existing.Builder.isWarrior())return null;
                        if(existing.Started<0)existing.Started=Now;
                        return Now-existing.Started>=existing.Work&&Native.Enough(city,existing.Cost)?existing:null;
                    }
                }
            }
            if(!CommissionNeeded(city,kind,true)){
                Write(city.data,key,Now+12);return null;
            }
            bool qualified=QualifiedWaiting(city,kind);
            if(!qualified&&Now>=ReadInt(city.data,"nominate_"+kind)){
                qualified=NominateWaiting(city,kind);
                Write(city.data,"nominate_"+kind,Now+(qualified?45:12));
            }
            if(Now<ReadInt(city.data,key))return null;
            if(!CommissionNeeded(city,kind,qualified)){
                Write(city.data,key,Now+12);return null;
            }
            var cost=native==null?Cost(kind):Sum(native.cost,Extra(kind,native.cost));
            if(!Native.Enough(city,cost)||!residents.TryGetValue(cityId,out var candidates))return null;
            Actor best=null;int value=int.MinValue;
            foreach(var a in candidates){
                if(!Available(city,a)||!ReferenceEquals(a.current_tile?.region?.island,site.region?.island)||!a.current_tile.reachableFrom(site))continue;
                int score=MaritimeRules.Preference(a.level,ReadInt(Native.Data(a),"xp"),a.hasTrait(BuilderTrait),a.getHappinessPercent(),a.money,Distance(a.current_tile,site));
                if(score>value){best=a;value=score;}
            }
            if(best==null||!StartJourney(best,city,site,-1,true))return null;
            if(!best.hasTrait(BuilderTrait)&&!best.addTrait(BuilderTrait,false)){
                EndJourney(journeys[best.getID()],true);return null;
            }
            builds[cityId]=new BuildWork {City=city,Data=city.data,Builder=best,Journey=journeys[best.getID()],
                Site=site,Kind=kind,Channel=channel,NativeAsset=native,Cost=cost,Extra=native==null?cost:Extra(kind,native.cost),
                Work=MaritimeRules.Work(kind,qualified,ReadInt(Native.Data(best),"builder_xp")),Qualified=qualified};
            return null;
        }
        static void CompleteBuild(BuildWork w,Actor ship,bool nativeCostAlreadyPaid)
        {
            if(w==null||!Current(ship)||!ExactCity(w.City)||!ReferenceEquals(w.City.data,w.Data))return;
            var cost=nativeCostAlreadyPaid?w.Extra:w.Cost;
            // Native cost is consumed exactly once; the extra maritime material uses the same authoritative stockpile transaction.
            if(!IsZero(cost)){
                if(!Native.Enough(w.City,cost))throw new InvalidOperationException("Prepared maritime stockpile changed during synchronous spawn.");
                Native.Spend(w.City,cost);
            }
            Write(Native.Data(ship),"home",w.City.getID());Write(Native.Data(ship),"built_by",w.Builder.getID());
            if(w.Channel=="coast"&&Native.GoodWater(ship.current_tile)) {
                Write(Native.Data(ship),"mooring_x",ship.current_tile.x);Write(Native.Data(ship),"mooring_y",ship.current_tile.y);
            }
            Write(w.City.data,BuildKey(w.Kind,w.Channel),Now+MaritimeRules.Cooldown(w.Qualified));
            builds.Remove(w.City.getID());EndJourney(w.Journey,true);
            if(Current(w.Builder)){
                Experience(w.Builder);
                var data=Native.Data(w.Builder);
                Write(data,"builder_xp",Math.Min(100000,ReadInt(data,"builder_xp")+1));
                Pay(w.Builder,Native.Realm(w.City),BuilderWage(Native.Realm(w.City)));
            }
            if(!fleet.ContainsKey(ship.getID())&&TryClass(ship,out var kind)){
                var vessel=new Vessel(ship,kind);fleet[ship.getID()]=vessel;IndexSupply(vessel);
            }
            Debug.Log("[MaritimeSociety] Built "+w.Kind+" actor="+ship.getID()+" city="+w.City.getID()+" builder="+w.Builder.getID()+" wood="+w.Cost.wood+" metal="+w.Cost.common_metals);
        }
        static bool BeforeNativeBuild(Docks __instance,City __0,out BuildWork __state,ref Actor __result)
        {
            __state=null;if(!Ready)return !modEnabled||faulted;
            try {
                if(!EnsureEpoch()||!ExactCity(__0)||Native.BuildingOf(__instance)==null)return false;
                var site=Shore(Native.BuildingOf(__instance).current_tile,__0);if(site==null)return false;
                ActorAsset asset;
                if(builds.TryGetValue(__0.getID(),out var current)&&current.Channel=="native")asset=current.NativeAsset;
                else asset=Native.AssetOf(Native.BuildingOf(__instance)).getRandomBoatAssetToBuild(__0);
                if(asset==null||__instance.countBoatTypes(asset.boat_type)>=1)return false;
                var id=asset.id;var kind=id.StartsWith("boat_transport",StringComparison.Ordinal)?VesselClass.Transport:
                    id.StartsWith("boat_trading",StringComparison.Ordinal)?VesselClass.Trade:VesselClass.Fishing;
                __state=PrepareBuild(__0,kind,"native",site,asset);
                if(__state==null)return false;
                scopedNativeBuild=__state; return true;
            }catch(Exception e){Fail(e);return false;}
        }
        static bool PreparedAsset(BuildingAsset __instance,City __0,ref ActorAsset __result)
        {
            if(scopedNativeBuild==null||!ReferenceEquals(scopedNativeBuild.City,__0))return true;
            __result=scopedNativeBuild.NativeAsset;return false;
        }
        static void AfterNativeBuild(Actor __result,BuildWork __state)
        {
            scopedNativeBuild=null;if(__state==null||__result==null)return;
            try{CompleteBuild(__state,__result,true);}catch(Exception e){Fail(e);}
        }
        static Exception CloseNativeBuild(Exception __exception){scopedNativeBuild=null;return __exception;}
        // The existing city scheduler now sees vacancies even while vessels are at sea.
        // Work from the scan's home roster, not another full world/actor scan.
        static void AttendFleetDemand(City city,List<Actor> candidates)
        {
            if(!homeFleet.TryGetValue(city.getID(),out var local)||local.Count==0||
                Now<ReadInt(city.data,"next_staff_review"))return;
            Write(city.data,"next_staff_review",Now+12);
            var realm=Native.Realm(city);
            if(MaritimeEmployed(candidates)>=MaritimeRules.LaborBudget(city.getPopulationPeople()))return;
            // Rank outstanding real demand instead of always favoring the first class.
            // Up to two nominations per city review, leaving time for regular crew work.
            var demand=vesselClasses.Select(kind=>new {kind,missing=local.Count(s=>Current(s.Actor)&&!s.Pirate&&
                    s.Kind==kind&&!ValidOfficer(s,ActorBy(s.Captain),true))-
                    candidates.Count(a=>CredentialAvailable(city,a)&&a.hasTrait(CaptainTrait(kind)))})
                .OrderByDescending(x=>x.missing).ThenBy(x=>x.kind);
            int nominations=0;
            foreach(var item in demand){
                var kind=item.kind;
                if(item.missing<=0||kind!=VesselClass.Fishing&&Native.Dock(city)==null&&!ports.ContainsKey(city.getID())||
                    Now<ReadInt(city.data,"nominate_"+kind))continue;
                bool made=NominateWaiting(city,kind);
                Write(city.data,"nominate_"+kind,Now+(made?45:12));
                if(made&&++nominations==2)break;
            }
            // Captains prepare crew for their own real complement, not an invented universal job pool.
            int wage=CrewWage(realm);
            if(wage<=0||Spendable(realm)<wage)return;
            int missing=0;Actor authority=null;
            foreach(var s in local){
                if(!Current(s.Actor)||s.Pirate||s.Captain==0)continue;
                int shortfall=MaritimeRules.Crew(s.Kind)-s.Crew.Count;
                var captain=ActorBy(s.Captain);
                if(shortfall<=0||!ValidOfficer(s,captain,true))continue;
                missing+=shortfall;if(authority==null)authority=captain;
            }
            if(missing<=0||authority==null||!SameRealm(authority,city))return;
            if(candidates.Count(a=>CredentialAvailable(city,a)&&a.hasTrait(CrewTrait)&&!HasCaptainCredential(a))>=missing)return;
            var recruit=candidates.Where(a=>CredentialAvailable(city,a)&&!a.hasTrait(CrewTrait)&&!HasCaptainCredential(a)&&
                MaritimeRules.AcceptsWork(wage,false,ReadInt(Native.Data(a),"xp"),a.money,0))
                .OrderByDescending(a=>MaritimeRules.Preference(a.level,ReadInt(Native.Data(a),"xp"),false,a.getHappinessPercent(),a.money,0))
                .ThenBy(a=>a.getID()).FirstOrDefault();
            if(recruit!=null&&recruit.addTrait(CrewTrait,false))Write(Native.Data(recruit),"appointed_by",authority.getID());
        }
        static void CoastalConstruction()
        {
            if(residents.Count==0)return;
            // One city per scheduler slice; only an existing fishing profession or coastal city supports dockless commissioning.
            var ids=residents.Keys.ToList();if(cityCursor>=ids.Count)cityCursor=0;var city=World.world.cities.get(ids[cityCursor++]);
            if(!ExactCity(city))return;
            if(residents.TryGetValue(city.getID(),out var cityResidents))AttendFleetDemand(city,cityResidents);
            if(city.getPopulationPeople()<8||Native.Dock(city)!=null||
                !BuildAllowed(city,VesselClass.Fishing))return;
            if(homeFleet.TryGetValue(city.getID(),out var existingFleet)&&existingFleet.Any(s=>s.Kind==VesselClass.Fishing&&Current(s.Actor)))return;
            WorldTile water=null,shore=null;
            if(builds.TryGetValue(city.getID(),out var existing)&&existing.Channel=="coast"){
                shore=existing.Site;water=shore?.neighbours.FirstOrDefault(x=>x!=null&&Native.GoodWater(x));
            }else if(residents.TryGetValue(city.getID(),out var list)) {
                foreach(var a in list) {
                    var t=a.current_tile;
                    if(Walkable(t)&&ReferenceEquals(t.zone?.city,city)&&(water=t.neighbours.FirstOrDefault(x=>x!=null&&Native.GoodWater(x)))!=null){shore=t;break;}
                }
            }
            if(water==null||shore==null)return;
            var work=PrepareBuild(city,VesselClass.Fishing,"coast",shore);
            if(work==null)return;
            // Existing OceanBox fishing spawner owns native registration and navigation.
            LaunchCoastal(work,water);
        }
    }
}

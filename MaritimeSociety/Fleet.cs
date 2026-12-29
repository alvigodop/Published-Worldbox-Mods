using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using HarmonyLib;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        sealed class Vessel
        {
            internal readonly Actor Actor; internal readonly ActorData Data; internal readonly VesselClass Kind;
            internal readonly long Id;
            internal long Captain,Home;
            internal bool Independent,Solo,TriedLocal;
            internal int Misses,SeekUntil,NextSearch;
            internal long Seeking,LastTried;
            internal readonly List<long> Crew=new List<long>();
            internal bool Pirate,AtPort,MayDepart,Serviced,DeparturePassed,Fast,ExtraStep;
            internal float Multiplier,VotedSpeed=1f,OceanCredit;
            internal int NextRecruit,NextPay,NextVote,NextReturn,NextMutiny,Grievance,NextDismiss;
            internal int NextDeparture,NextLeg,NextReview;
            internal bool RouteHeld,Dispatching;
            internal int HeldX=-1,HeldY=-1,HeldUntil;
            internal long LastCaptain,LastPort;
            internal int MooringX=-1,MooringY=-1;
            internal readonly VoyagePlan Plan=new VoyagePlan();
            internal string Council="Pending";
            internal string Petition="";
            internal string LastDamage="";
            internal int LastDamageHP,LastDamageTick;
            internal int YesSeats,TotalSeats;
            internal int LastX=-1,LastY=-1;
            internal Vessel(Actor a,VesselClass kind) {
                Actor=a;Data=Native.Data(a);Kind=kind;Id=a.getID();Captain=ReadLong(Data,"captain");Home=ReadLong(Data,"home");
                Pirate=IsPirateShip(a);NextPay=ReadInt(Data,"next_pay");NextMutiny=ReadInt(Data,"next_mutiny");
                Independent=!Pirate&&ReadInt(Data,"independent")==1;
                Misses=Math.Max(0,Math.Min(12,ReadInt(Data,"misses")));
                TriedLocal=ReadInt(Data,"tried_local")==1;
                Petition=ReadText(Data,"petition");
                Grievance=ReadInt(Data,"grievance");
                MooringX=ReadInt(Data,"mooring_x",-1);MooringY=ReadInt(Data,"mooring_y",-1);
                // V1 wrote a display-only pair of coordinates. Never replay those as orders.
                if(ReadInt(Data,"voyage_version")==2)
                    Plan.Restore(ReadText(Data,"itinerary"),MapBox.width,MapBox.height);
                foreach(string raw in ReadText(Data,"crew").Split(',')){
                    if(long.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var id)&&id>0&&!Crew.Contains(id)&&Crew.Count<MaritimeRules.Crew(kind))Crew.Add(id);
                }
            }
            internal Boat Boat=>ReferenceEquals(Data,Native.Data(Actor))?Native.BoatOf(Actor):null;
            internal bool IsOfficer(Actor a)=>a!=null&&(a.getID()==Captain||Crew.Contains(a.getID()))&&ReadLong(Native.Data(a),"assigned")==Id;
            internal bool Boarded(Actor a)=>a!=null&&Current(a)&&Boat!=null&&Native.Aboard(a)&&ReferenceEquals(Native.Inside(a),Boat)&&Native.HasPassenger(Boat,a);
            internal void SaveRoster(){
                if(ReadLong(Data,"captain")!=Captain)Write(Data,"captain",Captain);
                var roster=string.Join(",",Crew);
                if(ReadText(Data,"crew")!=roster)Write(Data,"crew",roster);
                if(ReadLong(Data,"home")!=Home)Write(Data,"home",Home);
                if(ReadInt(Data,"misses")!=Misses)Write(Data,"misses",Misses);
                if(ReadInt(Data,"tried_local")!=(TriedLocal?1:0))Write(Data,"tried_local",TriedLocal?1:0);
            }
        }
        static void ReleaseVessel(Vessel s)
        {
            foreach(long id in s.Crew.Concat(new[]{s.Captain}))ReleaseOfficer(s,ActorBy(id),false);
        }
        static void ReleaseOfficer(Vessel s,Actor a,bool land,WorldTile landing=null)
        {
            if(a==null||ReadLong(Native.Data(a),"assigned")!=s.Id)return;
            Write(Native.Data(a),"assigned",0L);Write(Native.Data(a),"offboard_since",0);
            if(journeys.TryGetValue(a.getID(),out var j)&&j.ShipId==s.Id)EndJourney(j,true);
            if(land&&s.Boarded(a)) {
                var shore=landing??Shore(s.Actor.current_tile,HomeOf(s));
                if(shore!=null&&Distance(shore,s.Actor.current_tile)<=3) {
                    Native.Disembark(a,s.Boat,shore);Native.RemovePassenger(s.Boat,a);
                }
            }
        }
        static City HomeOf(Vessel s)
        {
            if(s.Independent)return null;
            City home=s.Home>0?World.world.cities.get(s.Home):null;
            if(ExactCity(home)&&(!s.Pirate||MaritimeRules.CanTrade(Treatment(Native.Realm(home)))))return home;
            if(s.Pirate){home=PirateHome(s);if(ExactCity(home)){s.Home=home.getID();Write(s.Data,"home",s.Home);return home;}return null;}
            if(ExactCity(s.Actor.city))home=s.Actor.city;
            if(!ExactCity(home))home=OceanHome(s);
            if(ExactCity(home)){s.Home=home.getID();Write(s.Data,"home",s.Home);return home;}
            return null;
        }
        static City PortOf(Vessel s,City home,out WorldTile shore)
        {
            var tile=s.Actor.current_tile;
            City port=null;int best=MaritimeRules.SafeHarborRadius+1;
            shore=null;
            foreach(var p in ports.Values) {
                int distance=Distance(tile,p.Water);
                if(distance>=best||!ValidPort(p))continue;
                best=distance;port=p.City;shore=Shore(tile,p.City);
            }
            // Water tiles can have no city. Resolve native docks from the adjacent shore too.
            if(port==null){
                var local=tile?.zone?.city;
                if(ExactCity(local)&&Distance(tile,Native.Dock(local)?.current_tile)<=MaritimeRules.SafeHarborRadius)port=local;
                else if(ExactCity(home)&&Distance(tile,Native.Dock(home)?.current_tile)<=MaritimeRules.SafeHarborRadius)port=home;
                else if(ExactCity(home)&&s.Kind==VesselClass.Fishing&&
                    (s.MooringX>=0&&s.MooringY>=0&&s.MooringX<MapBox.width&&s.MooringY<MapBox.height
                        &&Distance(tile,World.world.GetTile(s.MooringX,s.MooringY))<=MaritimeRules.FishingMooringRadius||
                        s.MooringX<0&&Distance(tile,Shore(tile,home))<=MaritimeRules.FishingMooringRadius))port=home;
                else if(s.Seeking>0&&ExactCity(local=World.world.cities.get(s.Seeking))&&
                    Distance(tile,Native.Dock(local)?.current_tile)<=MaritimeRules.SafeHarborRadius)port=local;
                if(port!=null)shore=Shore(tile,port);
            }
            // Port presence and boarding feasibility are distinct. A blocked/missing
            // shore cannot grant a ship permission to depart without its complement.
            return port;
        }
        static bool Pending(Vessel ship,Actor a)
        {
            return a!=null&&journeys.TryGetValue(a.getID(),out var j)&&ReferenceEquals(j.Worker,a)&&j.ShipId==ship.Id&&
                ReferenceEquals(j.Data,Native.Data(a))&&a.isTask(WorkTask);
        }
        static bool ValidOfficer(Vessel ship,Actor a,bool captain)
        {
            if(a==null||ReadLong(Native.Data(a),"assigned")!=ship.Id||a.isWarrior()||!a.isAdult()||!a.isSapient())return false;
            if(!a.hasTrait(captain?CaptainTrait(ship.Kind):CrewTrait))return false;
            return true;
        }
        static bool RetainOfficer(Vessel ship,Actor a,bool captain)
        {
            if(!ValidOfficer(ship,a,captain))return false;
            int old=ReadInt(Native.Data(a),"offboard_since"),since=old;
            bool keep=MaritimeRules.RetainOfficer(Now,true,ship.Boarded(a),Pending(ship,a),ref since);
            if(since!=old)Write(Native.Data(a),"offboard_since",since);
            return keep;
        }
        static Actor Recruit(Vessel ship,City home,WorldTile shore,bool captain,Actor nominee=null)
        {
            if(!ExactCity(home)||ship.Pirate&&!MaritimeRules.CanTrade(Treatment(Native.Realm(home)))||!residents.TryGetValue(home.getID(),out var candidates))return null;
            if(nominee!=null&&!candidates.Contains(nominee))return null;
            var realm=Native.Realm(home);int wage=captain?CaptainWage(realm):CrewWage(realm);
            if(wage<=0||(ship.Pirate?ship.Actor.money:Spendable(realm))<wage)return null;
            int employed=MaritimeEmployed(candidates);
            if(employed>=MaritimeRules.LaborBudget(home.getPopulationPeople()))return null;
            Actor authority=captain?(ship.Pirate?ActorBy(ship.Captain):AppointingAuthority(home,ship.Kind)):ActorBy(ship.Captain);
            if(!Current(authority)&&!ship.Pirate)return null;
            string trait=captain?CaptainTrait(ship.Kind):CrewTrait;
            Actor best=null;int value=int.MinValue;
            foreach(var a in nominee==null?(IEnumerable<Actor>)candidates:new[]{nominee}) {
                if(!Available(home,a)||
                    (HasCaptainCredential(a)&&(!captain||!a.hasTrait(trait)))||
                    !ReferenceEquals(a.current_tile?.region?.island,shore.region?.island)||!a.current_tile.reachableFrom(shore))continue;
                int xp=ReadInt(Native.Data(a),"xp");
                if(!MaritimeRules.AcceptsWork(wage,captain,xp,a.money,ship.Grievance))continue;
                // Captain's former crew or family candidates can rise through experience; authority nominates rather than minting arbitrary roles.
                int score=MaritimeRules.Preference(a.level,xp,a.hasTrait(trait),a.getHappinessPercent(),a.money,Distance(a.current_tile,shore));
                if(captain&&a.hasTrait(CrewTrait))score+=30;
                if(captain&&authority!=null&&Native.Data(authority).family>0&&Native.Data(authority).family==Native.Data(a).family)score+=12;
                if(ship.Pirate&&captain&&!a.hasTrait(trait))continue;
                if(score>value||score==value&&best!=null&&a.getID()<best.getID()){best=a;value=score;}
            }
            if(best==null||!StartJourney(best,home,shore,ship.Id,false))return null;
            if(!best.hasTrait(trait)&&!best.addTrait(trait,false)) {
                if(journeys.TryGetValue(best.getID(),out var j))EndJourney(j,true);return null;
            }
            Write(Native.Data(best),"assigned",ship.Id);Write(Native.Data(best),"offboard_since",0);Write(Native.Data(best),"appointed_by",authority?.getID()??ship.Id);
            Debug.Log("[MaritimeSociety] "+trait+" appointed actor="+best.getID()+" ship="+ship.Id+" authority="+(authority?.getID()??ship.Id));
            return best;
        }
        static void Board(Vessel s,Actor a)
        {
            if(a==null||s.Boarded(a)||!journeys.TryGetValue(a.getID(),out var j)||!j.Arrived||j.ShipId!=s.Id||
                s.Boat==null||!s.AtPort||Distance(a.current_tile,s.Actor.current_tile)>3)return;
            EndJourney(j,false);
            Native.Embark(a,s.Boat);
            if(!s.Boarded(a))return; // Retain appointment for another safe boarding attempt.
            else if(s.Pirate)DetachFromLand(a);
        }
        // The neutral concept is flagged civ by WorldBox. Use the actor asset's native wild realm
        // (nomads for citizens, neutral animals for boats), never a civil kingdom or null.
        // Only political residence changes. Clan, language, culture, religion and family remain native.
        static bool IsPirateShip(Actor a) =>
            ReadInt(Native.Data(a),"pirate",a.asset.id=="oceanbox_pirate_ship"?1:0)!=0;
        static bool ActivePirate(Actor a)
        {
            if(!modEnabled||faulted||Native.Data(a)==null)return false;
            if(a.asset?.is_boat==true)return IsPirateShip(a);
            long id=ReadLong(Native.Data(a),"assigned");
            return id>0&&ReferenceEquals(epoch,Native.Epoch(World.world))&&fleet.TryGetValue(id,out var s)&&s.Pirate&&s.IsOfficer(a)&&s.Boarded(a);
        }
        static bool FreeHull(Actor a)=>modEnabled&&!faulted&&a?.asset?.is_boat==true&&Native.Data(a)!=null&&ReadInt(Native.Data(a),"independent")==1;
        static bool PirateCityAdmission(Actor __instance,City __0) => __0==null||!ActivePirate(__instance)&&!FreeHull(__instance);
        static bool PirateKingdomAdmission(Actor __instance,Kingdom __0) => __0==null||!__0.isCiv()||!ActivePirate(__instance)&&!FreeHull(__instance);
        static Kingdom LandlessRealm(Actor a)
        {
            var wild=World.world?.kingdoms_wild;if(wild==null||a?.asset==null)return null;
            var native=wild.get(a.asset.kingdom_id_wild);
            if(native!=null&&!native.isCiv())return native;
            var fallback=wild.get("neutral_animals");return fallback!=null&&!fallback.isCiv()?fallback:null;
        }
        static void DetachFromLand(Actor a)
        {
            if(!Current(a))return;var landless=LandlessRealm(a);if(landless==null)return;
            if(a.hasHomeBuilding())a.clearHomeBuilding();
            if(a.city!=null)a.joinCity(null);
            if(!ReferenceEquals(a.kingdom,landless))a.joinKingdom(landless);
        }
        static void ReconcilePirate(Vessel s,Actor captain,List<Actor> crew)
        {
            var neutral=LandlessRealm(s.Actor);if(neutral==null)return;
            DetachFromLand(s.Actor);
            SetOceanAffiliation(s,neutral.getID().ToString(CultureInfo.InvariantCulture));
            if(s.Boarded(captain))DetachFromLand(captain);
            foreach(var sailor in crew)DetachFromLand(sailor);
        }
        static void Service(Vessel s)
        {
            var boat=s.Boat;
            if(boat==null){s.Multiplier=0f;s.MayDepart=false;s.Serviced=false;return;}
            var home=HomeOf(s);
            var port=PortOf(s,home,out var shore);
            s.AtPort=port!=null;
            if(port!=null&&ReferenceEquals(port,home)&&s.Kind==VesselClass.Fishing&&
                s.MooringX<0&&Native.GoodWater(s.Actor.current_tile)){
                s.MooringX=s.Actor.current_tile.x;s.MooringY=s.Actor.current_tile.y;
                Write(s.Data,"mooring_x",s.MooringX);Write(s.Data,"mooring_y",s.MooringY);
            }
            var captain=ActorBy(s.Captain);
            if(!RetainOfficer(s,captain,true)){ReleaseOfficer(s,captain,false);s.Captain=0;captain=null;}
            for(int i=s.Crew.Count-1;i>=0;i--){
                Actor c=ActorBy(s.Crew[i]);
                if(!RetainOfficer(s,c,false)){ReleaseOfficer(s,c,false);s.Crew.RemoveAt(i);}
            }
            // A trained onboard officer can succeed a missing captain without waiting for a new shore appointment.
            if(s.Captain==0){
                var successor=s.Crew.Select(ActorBy).Where(a=>s.Boarded(a)&&a.hasTrait(CaptainTrait(s.Kind)))
                    .OrderByDescending(a=>ReadInt(Native.Data(a),"xp")).ThenByDescending(a=>a.level).FirstOrDefault();
                if(successor!=null){s.Crew.Remove(successor.getID());s.Captain=successor.getID();captain=successor;
                    Debug.Log("[MaritimeSociety] Maritime succession ship="+s.Id+" captain="+s.Captain);}
            }
            if(port!=null&&Now>=s.NextRecruit) {
                s.NextRecruit=Now+8;
                if(captain!=null&&!s.Boarded(captain)&&!Pending(s,captain)&&shore!=null&&SameRealm(captain,port))
                    StartJourney(captain,port,shore,s.Id,false);
                if(shore!=null&&CanHireAt(s,port,home)) {
                    foreach(long id in s.Crew){var c=ActorBy(id);
                        if(c!=null&&!s.Boarded(c)&&!Pending(s,c)&&SameRealm(c,port))StartJourney(c,port,shore,s.Id,false);}
                    if(s.Captain==0){
                        if(!s.Pirate&&!QualifiedWaiting(port,s.Kind))NominateWaiting(port,s.Kind);
                        captain=Recruit(s,port,shore,true);if(captain!=null)s.Captain=captain.getID();
                    }
                    else if(!s.Independent&&s.Crew.Count<MaritimeRules.Crew(s.Kind)&&s.Boarded(captain)) {
                        // Fill up to two actual openings in one reviewed port interval.
                        // The common recruiter rechecks labor, wages and unique assignment each time.
                        for(int i=0;i<2&&s.Crew.Count<MaritimeRules.Crew(s.Kind);i++){
                            var c=Recruit(s,port,shore,false);if(c==null)break;s.Crew.Add(c.getID());
                        }
                    }
                }
                if(!s.Pirate&&captain==null)
                    s.Misses=Math.Min(12,s.Misses+1);
            }
            Board(s,captain);
            foreach(long id in s.Crew)Board(s,ActorBy(id));
            // An appointed officer travelling to the vessel is not an abandoned hull.
            // Native hit/death processing retains the game's actual health bar and teardown.
            int nextWear=ReadInt(s.Data,"next_hull_wear"),priorWear=nextWear;
            bool protectedHull=MaritimeRules.ProtectFromWear(s.AtPort,captain!=null);
            int wear=MaritimeRules.UnstaffedHullDamage(Now,protectedHull,s.Actor.getMaxHealth(),ref nextWear);
            if(nextWear!=priorWear)Write(s.Data,"next_hull_wear",nextWear);
            int nextRepair=ReadInt(s.Data,"next_repair"),priorRepair=nextRepair;
            int repair=MaritimeRules.HarborRepair(Now,s.AtPort&&!Native.InCombat(s.Actor),s.Actor.getHealth(),s.Actor.getMaxHealth(),ref nextRepair);
            if(nextRepair!=priorRepair)Write(s.Data,"next_repair",nextRepair);
            if(repair>0)s.Actor.restoreHealth(repair);
            if(wear>0){
                Native.HullWear(s.Actor,wear);
                if(!Current(s.Actor)||s.Actor.getHealth()<=0){s.MayDepart=false;s.Multiplier=0;return;}
            }
            bool hasCaptain=s.Boarded(captain);
            var crew=s.Crew.Select(ActorBy).Where(s.Boarded).ToList();
            if(s.Independent&&hasCaptain){
                if(!AcceptAppointment(s,port,captain)){s.Serviced=false;s.SaveRoster();return;}
                home=port;
            }
            if(s.Pirate){
                ReconcilePirate(s,captain,crew);
                if(hasCaptain && port!=null && TryPetition(s,port,captain,crew))return;
            }
            s.Serviced=true;
            UpdateCouncil(s,port,hasCaptain?captain:null,crew);
            ManageShortage(s,home,port,captain,crew.Count);
            if(hasCaptain&&!s.Pirate&&captain.kingdom!=null&&captain.kingdom.isCiv()&&
                !ReferenceEquals(s.Actor.kingdom,captain.kingdom)){
                if(s.Actor.city!=null&&!ReferenceEquals(Native.Realm(s.Actor.city),captain.kingdom))s.Actor.joinCity(null);
                s.Actor.joinKingdom(captain.kingdom);SetOceanAffiliation(s,captain.kingdom.getID().ToString(CultureInfo.InvariantCulture));
            }
            if(!hasCaptain&&!s.Solo&&!s.AtPort&&home!=null&&Now>=s.NextReturn){
                s.NextReturn=Now+45;
                var reunion=captain!=null&&ExactCity(captain.city)&&SameRealm(captain,home)&&Native.Dock(captain.city)!=null?captain.city:home;
                var target=HomeWater(s,reunion);
                if(target!=null&&Distance(s.Actor.current_tile,target)>3)ReturnNative(s,target);
            }
            if(hasCaptain&&Now>=s.NextPay){
                s.NextPay=Now+120;Write(s.Data,"next_pay",s.NextPay); // mark attempt before any settlement
                int paid=0,total=1+crew.Count;
                if(Pay(captain,captain.kingdom,CaptainWage(Native.Realm(home)),s.Pirate?s.Actor:null))paid++;
                foreach(var c in crew)if(Pay(c,c.kingdom,CrewWage(Native.Realm(home)),s.Pirate?s.Actor:null))paid++;
                s.Grievance=Math.Max(0,Math.Min(12,s.Grievance+(paid==total?-1:1)));Write(s.Data,"grievance",s.Grievance);
                if(s.LastX!=-1&&Distance(s.Actor.current_tile,World.world.GetTile(s.LastX,s.LastY))>1){
                    Experience(s.Actor);Experience(captain);foreach(var c in crew)Experience(c);
                    // Earned succession credentials, conferred by an actual captain after service.
                    if(!crew.Any(c=>c.hasTrait(CaptainTrait(s.Kind)))) {
                        var apprentice=crew.Where(c=>ReadInt(Native.Data(c),"xp")>=4&&c.level>=2)
                            .OrderByDescending(c=>Native.Data(c).family>0&&Native.Data(c).family==Native.Data(captain).family)
                            .ThenByDescending(c=>ReadInt(Native.Data(c),"xp")).FirstOrDefault();
                        if(apprentice!=null&&apprentice.addTrait(CaptainTrait(s.Kind),false))
                            Write(Native.Data(apprentice),"appointed_by",captain.getID());
                    }
                }
                if(s.Actor.current_tile!=null){s.LastX=s.Actor.current_tile.x;s.LastY=s.Actor.current_tile.y;}
            }
            // Captain has unilateral personnel authority, but nobody is ejected into open water.
            if(hasCaptain&&s.AtPort&&shore!=null&&s.Grievance>=4&&crew.Count>1&&Now>=s.NextDismiss){
                s.NextDismiss=Now+120;
                var unhappy=crew.Where(a=>a.getHappinessPercent()<25).OrderBy(a=>a.getHappinessPercent()).FirstOrDefault();
                if(unhappy!=null&&Distance(shore,s.Actor.current_tile)<=3){
                    ReleaseOfficer(s,unhappy,true,shore);s.Crew.Remove(unhappy.getID());crew.Remove(unhappy);
                }
            }
            if(hasCaptain&&!s.Pirate&&s.Kind!=VesselClass.Fishing&&crew.Count>0&&s.Grievance>=3&&Now>=s.NextMutiny){
                s.NextMutiny=Now+300;Write(s.Data,"next_mutiny",s.NextMutiny);
                var supporters=crew.Where(c=>c.getHappinessPercent()<45).ToList();
                int yes=supporters.Count;
                bool captainYes=captain.getHappinessPercent()<45;
                var neutral=LandlessRealm(s.Actor);
                var successor=supporters.Where(c=>c.hasTrait(CaptainTrait(s.Kind))).OrderByDescending(c=>c.level).FirstOrDefault();
                // Authorization to break away never transfers a dissenting sailor's allegiance.
                if(neutral!=null&&MaritimeRules.MutinyAllowed(s.Kind,crew.Count,captainYes,yes,successor!=null)) {
                    if(!captainYes){
                        ReleaseOfficer(s,captain,false);
                        s.Crew.Remove(successor.getID());
                        s.Captain=successor.getID();captain=successor;
                    }
                    s.Pirate=true;Write(s.Data,"pirate",1);
                    Write(s.Data,"next_petition",Now+AllegianceCooldown);
                    s.Petition="";Write(s.Data,"petition","");
                    // Non-consenting people keep their kingdom and disembark as regular passengers.
                    foreach(long id in s.Crew.ToArray()){
                        var sailor=ActorBy(id);
                        if(sailor==null||!supporters.Contains(sailor)){
                            ReleaseOfficer(s,sailor,false);s.Crew.Remove(id);continue;
                        }
                        DetachFromLand(sailor);
                    }
                    // Home is a service port, never land citizenship; discard the old allegiance route.
                    s.Home=0;home=PirateHome(s);if(ExactCity(home))s.Home=home.getID();
                    s.Plan.Clear();SavePlan(s);s.NextDeparture=s.NextVote=s.HeldUntil=0;s.RouteHeld=false;
                    ReconcilePirate(s,captain,s.Crew.Select(ActorBy).Where(s.Boarded).ToList());
                    Debug.Log("[MaritimeSociety] Mutiny ship="+s.Id+" captain="+s.Captain+" yes="+yes+"/"+crew.Count);
                }
            }
            s.SaveRoster();
            if(hasCaptain&&!s.Solo&&s.Captain==s.LastCaptain)AdvanceVoyage(s,home);
        }
        static void Experience(Actor a) {
            Native.XP(a,1);Write(Native.Data(a),"xp",Math.Min(100000,ReadInt(Native.Data(a),"xp")+1));
        }
        static Vessel FindVessel(Actor a)
        {
            if(!modEnabled||faulted||Native.Data(a)==null||!ReferenceEquals(epoch,Native.Epoch(World.world)))return null;
            if(fleet.TryGetValue(a.getID(),out var s)&&ReferenceEquals(s.Actor,a)&&ReferenceEquals(s.Data,Native.Data(a)))return s;
            // A fresh boat can receive its first route before the next scheduled population scan.
            if(a.asset==null||!a.asset.is_boat||!Ready||!Current(a)||!TryClass(a,out var kind))return null;
            return fleet[a.getID()]=new Vessel(a,kind);
        }
        // Do not require the fleet scan or motion tick: paused native damage and freshly loaded
        // hulls use persisted ship XP. The native damage and death owners remain in control.
        static float ExperiencedHullHit(Actor actor,float damage)
        {
            if(!modEnabled||faulted||!Current(actor)||!TryClass(actor,out _))return damage;
            return MaritimeRules.HullDamage(damage,ReadInt(Native.Data(actor),"xp"));
        }
        static void NativeHullHit(Actor __instance,ref float __0,AttackType __2,out int __state)
        {
            __state=-1;
            if(!modEnabled||faulted||__instance?.asset?.is_boat!=true||!Current(__instance)||!TryClass(__instance,out _))return;
            __state=__instance.getHealth();
            // Ordinary physical damage only; explicit divine/age/disease/kill effects remain native.
            if(!Native.IsHullWear(__instance)&&(__2==AttackType.Weapon||__2==AttackType.Other||__2==AttackType.Explosion||__2==AttackType.Water))
                __0=ExperiencedHullHit(__instance,__0);
        }
        static void NativeHullHitDone(Actor __instance,AttackType __2,int __state)
        {
            if(__state<0||!Current(__instance)||!fleet.TryGetValue(__instance.getID(),out var s)||
                !ReferenceEquals(s.Actor,__instance)||!ReferenceEquals(s.Data,Native.Data(__instance)))return;
            int loss=__state-__instance.getHealth();
            if(loss<=0)return;
            s.LastDamage=Native.IsHullWear(__instance)?"Neglect":__2.ToString();
            s.LastDamageHP=loss;s.LastDamageTick=Now;
        }
        static void MovementDelta(Actor __instance,ref float __result)
        {
            var ship=FindVessel(__instance);if(ship!=null)__result*=CanMove(ship)?ship.Multiplier:0f;
        }
        static bool BeforeRoute(Actor __instance,WorldTile __0,ref ai.ExecuteEvent __result)
        {
            var s=FindVessel(__instance);
            if(s==null||!Ready||__0==null)return true;
            if(!AdmitRoute(s,__0)) {__result=ai.ExecuteEvent.False;return false;}
            return true;
        }
        static void BeforeUnload(Boat __instance,bool __1,out List<Actor> __state)
        {
            __state=null;if(__1)return; // sinking/emergency must unload everyone
            var s=FindVessel(Native.ActorOf(__instance));
            if(s==null||!Ready||!Current(Native.ActorOf(__instance)))return;
            __state=__instance.getPassengers().Where(s.IsOfficer).Where(Current).ToList();
            foreach(var a in __state)Native.Passengers(__instance).Remove(a);
        }
        static void AfterUnload(Boat __instance,List<Actor> __state)
        {
            if(__state==null)return;
            foreach(var a in __state)if(Current(a)&&ReferenceEquals(Native.Inside(a),__instance))Native.Passengers(__instance).Add(a);
        }
        static Exception CloseUnload(Boat __instance,List<Actor> __state,Exception __exception) {
            if(__exception!=null)AfterUnload(__instance,__state);
            return __exception;
        }
        static void CountPassengers(Boat __instance,ref int __result)
        {
            var s=FindVessel(Native.ActorOf(__instance));if(s!=null)__result=Math.Max(0,__instance.getPassengers().Count(a=>!s.IsOfficer(a)));
        }
        static void HasPassengers(Boat __instance,ref bool __result)
        {
            var s=FindVessel(Native.ActorOf(__instance));if(s!=null)__result=__instance.getPassengers().Any(a=>!s.IsOfficer(a));
        }
    }
}

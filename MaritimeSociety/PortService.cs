using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        // Build 719 otherwise destroys a boat two months after losing its dock.
        // A voluntarily independent hull has its own wear clock until rehired.
        static bool CheckDocklessHull(Actor __0)
        {
            if(!FreeHull(__0))return true;
            Native.Data(__0).removeInt("existence_check");
            return false;
        }
        static Kingdom ServiceRealm(Vessel s,City home)
        {
            if(s.Independent)return null;
            var k=s.Actor.kingdom;
            return k!=null&&k.isAlive()&&k.isCiv()?k:ExactCity(home)?Native.Realm(home):null;
        }

        static WorldTile SearchWater(Vessel s,City city)
        {
            if(!ExactCity(city))return null;
            if(ports.TryGetValue(city.getID(),out var p)&&ValidPort(p)&&ReferenceEquals(p.City,city))return p.Water;
            return Native.Dock(city)==null?null:HomeWater(s,city);
        }

        static bool CanHireAt(Vessel s,City port,City home)=>ExactCity(port)&&
            (s.Pirate?MaritimeRules.CanTrade(Treatment(Native.Realm(port))):
                s.Independent||ReferenceEquals(Native.Realm(port),ServiceRealm(s,home)));

        // Derive inbound reservations from the current fleet, not another registry.
        static int HarborCandidates(Vessel s,City city)
        {
            var realm=Native.Realm(city);int wage=CaptainWage(realm);
            if(wage<=0||Spendable(realm)<wage||!Current(AppointingAuthority(city,s.Kind))||
                !residents.TryGetValue(city.getID(),out var workers)||
                MaritimeEmployed(workers)>=MaritimeRules.LaborBudget(city.getPopulationPeople()))return 0;
            return workers.Where(a=>CredentialAvailable(city,a)&&(!HasCaptainCredential(a)||a.hasTrait(CaptainTrait(s.Kind)))&&
                MaritimeRules.AcceptsWork(wage,true,ReadInt(Native.Data(a),"xp"),a.money,0)).Take(8).Count();
        }
        static int HarborPromises(Vessel s,long city)=>ships.Count(v=>v!=s&&v.Captain==0&&
            (v.Seeking==city||v.AtPort&&v.LastPort==city&&v.Seeking==0)&&Current(v.Actor));
        static Dictionary<long,int> HarborLoads(Vessel s)
        {
            var loads=new Dictionary<long,int>();
            foreach(var v in ships){
                if(v==s||v.Captain!=0||!Current(v.Actor))continue;
                long city=v.Seeking>0?v.Seeking:v.AtPort?v.LastPort:0;if(city<=0)continue;
                loads.TryGetValue(city,out int count);loads[city]=count+1;
            }
            return loads;
        }
        static bool HarborRoom(Vessel s,City city)=>ExactCity(city)&&
            MaritimeRules.HarborHasRoom(HarborCandidates(s,city),HarborPromises(s,city.getID()));

        // Only on a search decision, never per frame. Prefer an untried port with
        // actual hiring capacity. Appointment still goes through Recruit at the shore.
        static City FindHarbor(Vessel s,City here,Kingdom realm,bool foreign)
        {
            City best=null;long score=long.MaxValue;var loads=HarborLoads(s);
            foreach(var city in World.world.cities.list){
                if(!ExactCity(city)||ReferenceEquals(city,here))continue;
                var k=Native.Realm(city);
                if(realm!=null&&(ReferenceEquals(realm,k)==foreign||foreign&&realm.isEnemy(k)))continue;
                var water=SearchWater(s,city);
                if(water==null||Distance(s.Actor.current_tile,water)<=3)continue;
                loads.TryGetValue(city.getID(),out int promised);
                if(!MaritimeRules.HarborHasRoom(HarborCandidates(s,city),promised))continue;
                bool qualified=QualifiedWaiting(city,s.Kind);
                long rank=(long)Distance(s.Actor.current_tile,water)+promised*40+(qualified?0:60)+(city.getID()==s.LastTried?2000:0);
                if(rank<score){score=rank;best=city;}
            }
            return best;
        }

        static void SetIndependent(Vessel s,bool value)
        {
            s.Independent=value;Write(s.Data,"independent",value?1:0);
        }
        static bool LeaveEmpty(Vessel s)
        {
            var neutral=LandlessRealm(s.Actor);
            if(neutral==null||s.Pirate||s.Captain!=0||s.Crew.Count!=0||HasRiders(s)||Native.Taxi(s.Boat)!=null)return false;
            SetIndependent(s,true);
            DetachFromLand(s.Actor);
            if(s.Actor.city!=null||!ReferenceEquals(s.Actor.kingdom,neutral)){
                SetIndependent(s,false);return false;
            }
            SetOceanAffiliation(s,neutral.getID().ToString(CultureInfo.InvariantCulture));
            s.Home=0;s.MooringX=s.MooringY=-1;
            Write(s.Data,"mooring_x",-1);Write(s.Data,"mooring_y",-1);
            s.Plan.Clear();SavePlan(s);s.Petition="";Write(s.Data,"petition","");
            s.TriedLocal=false;s.SaveRoster();
            return true;
        }
        static bool AcceptAppointment(Vessel s,City port,Actor captain)
        {
            if(!s.Independent||s.Pirate||!ExactCity(port)||!SameRealm(captain,port)||
                !s.Boarded(captain)||!ValidOfficer(s,captain,true)||s.Captain!=captain.getID())return false;
            var realm=Native.Realm(port);
            SetIndependent(s,false);
            bool ok=false;
            try {
                s.Actor.joinKingdom(realm);s.Actor.joinCity(port);
                if(!ReferenceEquals(s.Actor.kingdom,realm)||!ReferenceEquals(s.Actor.city,port))return false;
                SetOceanAffiliation(s,realm.getID().ToString(CultureInfo.InvariantCulture));
                s.Home=port.getID();s.Misses=0;s.Seeking=0;s.TriedLocal=false;s.SaveRoster();
                ok=true;return true;
            } finally {
                if(!ok){SetIndependent(s,true);DetachFromLand(s.Actor);}
            }
        }
        static void ManageShortage(Vessel s,City home,City port,Actor captain,int aboard)
        {
            s.Solo=false;
            if(s.Pirate||MaritimeRules.CanDepart(s.Kind,s.Boarded(captain),aboard)){
                s.Misses=0;s.TriedLocal=false;s.Seeking=0;s.NextSearch=0;return;
            }
            if(captain!=null&&!s.Boarded(captain)){s.Council="Captain offboard";s.Seeking=0;return;}
            bool waiting=s.Crew.Any(id=>Pending(s,ActorBy(id)));
            if(captain==null&&!s.AtPort&&!ExactCity(home))s.Misses=Math.Max(5,s.Misses);
            int hp=s.Actor.getHealth(),max=s.Actor.getMaxHealth();
            if(!MaritimeRules.IndependentWork(s.Misses,s.Pirate,waiting,s.AtPort&&captain==null,hp,max,
                ExactCity(port)&&QualifiedWaiting(port,s.Kind))){
                if(s.AtPort&&s.Captain==0&&hp<max)s.Council="Repairing";
                return;
            }
            s.Solo=true;s.MayDepart=true;s.Multiplier=.5f;s.RouteHeld=false;
            s.Council="Short-handed work";
            if(s.Plan.First!=null){s.Plan.Clear();SavePlan(s);}
            if(Native.InCombat(s.Actor)||HasRiders(s)||Native.Taxi(s.Boat)!=null)return;
            var realm=ServiceRealm(s,home);
            if(s.Seeking!=0){
                var dest=World.world.cities.get(s.Seeking);
                var target=SearchWater(s,dest);
                if(target==null||ReferenceEquals(dest,port)||Now>=s.SeekUntil||
                    realm!=null&&!ReferenceEquals(Native.Realm(dest),realm)||
                    Now>=s.NextSearch&&!HarborRoom(s,dest)){
                    s.LastTried=s.Seeking;s.Seeking=0;s.NextSearch=Now+36;s.NextRecruit=0;
                    if(!ReferenceEquals(dest,port))s.Misses=Math.Min(12,s.Misses+1);
                    return;
                }
                if(Now>=s.NextSearch)s.NextSearch=Now+36;
                s.Council="Seeking port";
                if(Now>=s.NextLeg)DispatchLeg(s,target);
                return;
            }
            if(Now<s.NextSearch||s.Misses<6&&hp>max*.6)return;
            s.NextSearch=Now+36;
            var local=FindHarbor(s,port,realm,false);
            if(local==null)s.Misses=Math.Min(12,s.Misses+1);
            if(!s.Independent&&s.Misses>=12&&realm!=null&&local==null&&s.Captain==0&&s.Crew.Count==0){
                var other=FindHarbor(s,port,realm,true);
                if(MaritimeRules.CanSeekNewRealm(s.Misses,s.TriedLocal,local!=null,s.Captain==0,
                    s.Crew.Count==0,Native.InCombat(s.Actor),other!=null)&&LeaveEmpty(s))local=other;
            }
            if(local==null)return;
            if(!s.Independent)s.TriedLocal=true;
            s.Seeking=local.getID();s.SeekUntil=Now+120;s.Council="Seeking port";
            DispatchLeg(s,SearchWater(s,local));
        }
    }
}

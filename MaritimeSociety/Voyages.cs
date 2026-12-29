using System;
using System.Collections.Generic;
using System.Linq;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        static int Skill(Actor a) => MaritimeRules.SailingSkill(a.level,ReadInt(Native.Data(a),"xp"));

        static bool Vote(Vessel s,Motion proposal,Actor captain,List<Actor> crew,bool incumbent=false)
        {
            if(!s.Boarded(captain))return false;
            int missing=Math.Max(0,MaritimeRules.Crew(s.Kind)-crew.Count);
            bool Supports(Actor a) => MaritimeRules.Supports(proposal,a.getHappinessPercent(),
                s.Grievance,missing,ReadInt(Native.Data(a),"xp"));
            int leadershipTotal=0,leadershipYes=0;
            foreach(var a in s.Boat.getPassengers()){
                if(!Current(a)||s.IsOfficer(a)||!s.Boarded(a))continue;
                int weight=MaritimeRules.LeadershipRank(a.isKing(),a.isCityLeader());
                if(weight==0)continue;
                leadershipTotal+=weight;if(Supports(a))leadershipYes+=weight;
            }
            bool ship=MaritimeRules.ShipSupports(proposal,missing,s.Grievance,ReadInt(s.Data,"xp"));
            var kind=proposal==Motion.Passenger?VoteKind.ShipRoute:VoteKind.Ordinary;
            double yes=MaritimeRules.LeadershipVote(kind,
                MaritimeRules.YesWeight(kind,crew.Count,ship,Supports(captain),crew.Count(Supports)),
                leadershipTotal,leadershipYes);
            return MaritimeRules.Decide(yes,incumbent);
        }

        static bool CanMove(Vessel s)
        {
            if(!s.Serviced||s.RouteHeld&&(s.AtPort||!Native.InCombat(s.Actor)))return false;
            if(s.Solo)return s.MayDepart;
            if(!s.AtPort)return true;
            return s.MayDepart&&s.Boarded(ActorBy(s.Captain));
        }

        static void UpdateCouncil(Vessel s,City port,Actor captain,List<Actor> crew)
        {
            long portId=port?.getID()??0;
            long captainId=captain?.getID()??0;
            if(s.LastCaptain!=captainId||s.LastPort!=portId) {
                s.NextDeparture=s.NextReview=s.NextVote=s.HeldUntil=0;
                s.DeparturePassed=s.Fast=s.RouteHeld=false;
                s.LastCaptain=captainId;s.LastPort=portId;
            }
            bool staffed=MaritimeRules.CanDepart(s.Kind,captain!=null,crew.Count);
            if(!staffed){s.DeparturePassed=false;s.NextDeparture=0;}
            else if(s.AtPort&&Now>=s.NextDeparture){
                s.DeparturePassed=Vote(s,Motion.Depart,captain,crew,s.DeparturePassed);
                s.NextDeparture=Now+12;
            }
            s.MayDepart=staffed&&(!s.AtPort||s.DeparturePassed);
            if(captain!=null&&Now>=s.NextVote) {
                s.NextVote=Now+80;
                s.Fast=Vote(s,Motion.Speed,captain,crew,s.Fast);
                s.VotedSpeed=s.Fast?1.1f:.85f;
            }
            s.Multiplier=s.AtPort&&!s.MayDepart?0f:MaritimeRules.Speed(s.Kind,captain!=null,s.AtPort,crew.Count,
                captain==null?1:Skill(captain),crew.Count==0?1:crew.Average(a=>(float)Skill(a)),s.VotedSpeed);
            if(captain==null){
                s.RouteHeld=false;
                s.Council=s.AtPort?"Awaiting captain":"Emergency return";
            } else if(s.AtPort&&!s.MayDepart)s.Council="Departure held";
            else if(s.RouteHeld)s.Council="Route held";
            else if(s.Plan.First==null)s.Council=s.AtPort?"Departure approved":"Underway";
            else s.Council=s.Plan.First.Purpose==Motion.Return?"Returning":"Route approved";
        }

        static void SavePlan(Vessel s)
        {
            string value=s.Plan.ToString();
            if(ReadText(s.Data,"itinerary")!=value)Write(s.Data,"itinerary",value);
            if(ReadInt(s.Data,"voyage_version")!=2)Write(s.Data,"voyage_version",2);
        }
        static bool HasRiders(Vessel s) => s.Boat.getPassengers().Any(a=>Current(a)&&!s.IsOfficer(a));
        static bool SafeDestination(Vessel s,WorldTile target)
        {
            if(target==null)return false;
            if(!s.Pirate)return true;
            var city=target.zone?.city;
            if(!ExactCity(city))
                city=ports.Values.Where(p=>Distance(target,p.Water)<=5&&ExactCity(p.City))
                    .OrderBy(p=>Distance(target,p.Water)).FirstOrDefault()?.City;
            return !ExactCity(city)||MaritimeRules.CanTrade(Treatment(Native.Realm(city)));
        }
        static bool AdmitRoute(Vessel s,WorldTile target)
        {
            if(!s.Serviced||!SafeDestination(s,target)||s.AtPort&&!s.MayDepart)return false;
            if(s.Dispatching)return true;
            if(s.Solo)return s.Seeking==0||Native.InCombat(s.Actor)||
                Distance(target,SearchWater(s,World.world.cities.get(s.Seeking)))<=2;
            var captain=ActorBy(s.Captain);
            var home=HomeOf(s);var water=home==null?null:HomeWater(s,home);
            bool returning=Distance(water,target)<=3;
            // A stranded boat may seek safety without a ballot. Never authorize an outbound voyage.
            if(!s.Boarded(captain))return !s.AtPort&&(returning||water==null);
            if(s.HeldX==target.x&&s.HeldY==target.y&&Now<s.HeldUntil)return false;
            var first=s.Plan.First;
            var passenger=Native.Taxi(s.Boat)?.getTileTarget();
            var motion=Distance(target,passenger)<=4?Motion.Passenger:returning?Motion.Return:Motion.Destination;
            // Combat steering and emergencies belong to the native AI, not to the itinerary.
            if(Native.InCombat(s.Actor)&&!s.AtPort)return true;
            if(first!=null&&first.Near(target.x,target.y,0)&&first.Purpose==motion)return !s.RouteHeld;
            var crew=s.Crew.Select(ActorBy).Where(s.Boarded).ToList();
            if(!Vote(s,motion,captain,crew)) {
                s.HeldX=target.x;s.HeldY=target.y;s.HeldUntil=Now+12;
                if(first==null||first.Near(target.x,target.y,0)){s.RouteHeld=true;s.Council="Route held";}
                return false;
            }
            bool active=s.Plan.Offer(target.x,target.y,motion);
            if(active) {
                s.RouteHeld=false;s.NextReview=Now+24;s.NextLeg=Now+30;
                s.Council=motion==Motion.Return?"Returning":"Route approved";
                // Trade and patrol loops choose their own next leg. Only an actual transport
                // delivery proposes an automatic follow-on voyage, after passenger unload.
                if(motion==Motion.Passenger&&s.Kind==VesselClass.Transport&&!returning&&water!=null&&
                    Vote(s,Motion.Return,captain,crew))s.Plan.Offer(water.x,water.y,Motion.Return);
            }
            SavePlan(s);
            return active;
        }

        static void AdvanceVoyage(Vessel s,City home)
        {
            if(s.AtPort&&!s.MayDepart||Native.InCombat(s.Actor)||s.Actor.current_tile==null)return;
            var stop=s.Plan.First;
            if(stop==null) {
                if(s.RouteHeld&&Now>=s.HeldUntil){
                    var retry=World.world.GetTile(s.HeldX,s.HeldY);
                    if(!SafeDestination(s,retry)){s.RouteHeld=false;return;}
                    if(AdmitRoute(s,retry))DispatchLeg(s,retry);
                }
                return;
            }
            var tile=s.Actor.current_tile;
            var target=World.world.GetTile(stop.X,stop.Y);
            var taxi=Native.Taxi(s.Boat);
            bool waiting=stop.Purpose==Motion.Passenger&&HasRiders(s);
            bool invalid=!SafeDestination(s,target)||
                stop.Purpose==Motion.Return&&(home==null||Distance(HomeWater(s,home),target)>3)||
                stop.Purpose==Motion.Passenger&&!waiting&&taxi==null;
            if(invalid||stop.Near(tile.x,tile.y,2)&&!waiting) {
                s.Plan.Complete();SavePlan(s);
                s.RouteHeld=false;s.NextLeg=Now+3;s.NextReview=0;
                s.Council=invalid?"Route cleared":s.Plan.Count==0?"Arrived":"Next stop";
                return;
            }
            if(Now>=s.NextReview) {
                var crew=s.Crew.Select(ActorBy).Where(s.Boarded).ToList();
                bool approved=Vote(s,stop.Purpose,ActorBy(s.Captain),crew,!s.RouteHeld);
                if(s.RouteHeld&&approved)s.NextLeg=0;
                s.RouteHeld=!approved;s.NextReview=Now+24;
                s.Council=approved?"Route approved":"Route held";
            }
            if(s.RouteHeld||Now<s.NextLeg||Native.UsingPath(s.Actor)||s.Actor.is_moving||
                stop.Purpose==Motion.Return&&(HasRiders(s)||taxi!=null))return;
            if(waiting&&stop.Near(tile.x,tile.y,2))return;
            if(oceanShips.TryGetValue(s.Id,out var wrapper)&&HasOceanPath(wrapper))return;
            DispatchLeg(s,target);
        }
        static void DispatchLeg(Vessel s,WorldTile target)
        {
            s.NextLeg=Now+30;
            s.Dispatching=true;
            try{ReturnNative(s,target);}
            finally{s.Dispatching=false;}
        }
    }
}

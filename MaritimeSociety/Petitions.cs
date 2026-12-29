using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        const int AllegianceCooldown=300;
        static MethodInfo blocsOf,blocDecision;
        static FieldInfo clanSeats,clanCities,clanCoast,clanOutlook;
        static float parliamentInertia;

        static void BindPetitions()
        {
            var clan=RequiredType("DiplomacyOverhaul.ParliamentClan");
            var blocs=RequiredType("DiplomacyOverhaul.Blocs");
            var list=typeof(List<>).MakeGenericType(clan);
            blocsOf=Required(blocs,"Of",typeof(Kingdom),list);
            blocDecision=Required(blocs,"Decide",list,blocsOf.ReturnType,typeof(float[]),clan,typeof(float));
            FieldInfo Field(string name) => AccessTools.Field(clan,name)??throw new MissingFieldException(clan.FullName,name);
            clanSeats=Field("seats");clanCities=Field("cities");clanCoast=Field("coast");clanOutlook=Field("x");
            parliamentInertia=(float)AccessTools.Field(parliamentClans.DeclaringType,"Inertia").GetRawConstantValue();
        }

        // Use the actual Parliament membership, seat counts, bloc merger and voting threshold.
        // This motion concerns one vessel. Passing it must never enact a general law.
        static bool ParliamentAccepts(Vessel s,City port,Kingdom realm,PiratePolicy policy,int payroll)
        {
            var clans=parliamentClans.Invoke(null,new object[]{realm}) as IList;
            if(clans==null||clans.Count==0)return false;
            var scores=new float[clans.Count];
            bool funded=Spendable(realm)>=payroll;
            for(int i=0;i<clans.Count;i++){
                var member=clans[i];
                bool local=((List<City>)clanCities.GetValue(member)).Contains(port);
                scores[i]=MaritimeRules.PetitionScore(policy,funded,local,
                    (float)clanCoast.GetValue(member),(float)clanOutlook.GetValue(member));
            }
            var blocs=blocsOf.Invoke(null,new object[]{realm,clans});
            var votes=blocDecision.Invoke(null,new object[]{clans,blocs,scores,null,parliamentInertia}) as bool[];
            if(votes==null||votes.Length!=clans.Count)return false;
            for(int i=0;i<votes.Length;i++){
                int seats=(int)clanSeats.GetValue(clans[i]);
                if(seats<=0)continue;
                s.TotalSeats+=seats;
                if(votes[i])s.YesSeats+=seats;
            }
            return MaritimeRules.AcceptPetition(s.YesSeats,s.TotalSeats);
        }

        static void RecordPetition(Vessel s,Kingdom realm,string result)
        {
            string tally=s.TotalSeats>0?" "+s.YesSeats+"/"+s.TotalSeats:"";
            s.Petition=result+tally+" · "+realm.data.name;
            Write(s.Data,"petition",s.Petition);
            Debug.Log("[MaritimeSociety] Petition ship="+s.Id+" kingdom="+realm.getID()+" "+result+tally);
        }

        static bool TryPetition(Vessel s,City port,Actor captain,List<Actor> crew)
        {
            if(!s.Pirate||!s.AtPort||!ExactCity(port)||Now<ReadInt(s.Data,"next_petition")||
                crew.Count==0||crew.Count!=s.Crew.Count||!s.Boarded(captain))return false;
            var realm=Native.Realm(port);
            var policy=Treatment(realm);
            if(!MaritimeRules.CanTrade(policy))return false;
            int captainWage=CaptainWage(realm),crewWage=CrewWage(realm);
            bool Accepts(Actor a,int wage)=>MaritimeRules.WantsToJoin(policy,wage,a.getHappinessPercent(),s.Grievance);
            bool captainYes=Accepts(captain,captainWage);
            bool shipYes=policy==PiratePolicy.Friendly||s.Grievance>=2;
            var willing=crew.Where(a=>Accepts(a,crewWage)).ToList();
            var leader=captainYes?captain:willing.Where(a=>a.hasTrait(CaptainTrait(s.Kind))&&Accepts(a,captainWage))
                .OrderByDescending(a=>ReadInt(Native.Data(a),"xp")).ThenByDescending(a=>a.level).FirstOrDefault();
            Write(s.Data,"next_petition",Now+AllegianceCooldown);
            s.YesSeats=s.TotalSeats=0;
            if(!MaritimeRules.CanPetition(s.Kind,crew.Count,shipYes,captainYes,willing.Count,leader!=null)){
                RecordPetition(s,realm,"Crew declined");return false;
            }
            willing.Remove(leader);
            if(!ParliamentAccepts(s,port,realm,policy,captainWage+crewWage*willing.Count)){
                RecordPetition(s,realm,s.TotalSeats>0?"Parliament declined":"No seats");return false;
            }

            // Keep both votes and the transfer synchronous. Check the actual port and manifest again.
            var officers=crew.Concat(new[]{captain}).ToArray();
            if(!Current(s.Actor)||!ReferenceEquals(Native.Data(s.Actor),s.Data)||!IsPirateShip(s.Actor)||
                !ExactCity(port)||!ReferenceEquals(Native.Realm(port),realm)||Treatment(realm)!=policy||
                !ReferenceEquals(PortOf(s,HomeOf(s),out _),port)||
                officers.Any(a=>!s.IsOfficer(a)||!s.Boarded(a)||a.city!=null||a.kingdom==null||a.isKingdomCiv()))return false;
            var joining=willing.Concat(new[]{leader,s.Actor}).ToArray();
            if(!TransferPirates(s,port,realm,joining))return false;
            foreach(var a in officers)if(a!=leader&&!willing.Contains(a))ReleaseOfficer(s,a,false);
            s.Captain=leader.getID();s.Crew.Clear();s.Crew.AddRange(willing.Select(a=>a.getID()));
            s.Home=port.getID();s.SaveRoster();
            s.Grievance=0;Write(s.Data,"grievance",0);
            s.NextMutiny=Now+AllegianceCooldown;Write(s.Data,"next_mutiny",s.NextMutiny);
            s.Plan.Clear();SavePlan(s);
            s.HeldUntil=s.NextDeparture=s.NextVote=s.NextReview=s.NextLeg=0;
            s.LastCaptain=s.LastPort=0;s.RouteHeld=s.DeparturePassed=s.MayDepart=s.Serviced=false;
            RecordPetition(s,realm,"Joined");
            return true;
        }

        static bool TransferPirates(Vessel s,City port,Kingdom realm,Actor[] joining)
        {
            // Only the consenting, currently embarked officers and this hull leave pirate protection.
            // No roster, voyage, pay or personal identity changes until native membership reads back.
            s.Pirate=false;Write(s.Data,"pirate",0);
            bool complete=false;
            try {
                foreach(var a in joining){
                    a.joinKingdom(realm);a.joinCity(port);
                    if(!ReferenceEquals(a.kingdom,realm)||!ReferenceEquals(a.city,port))return false;
                }
                if(joining.Any(a=>a!=s.Actor&&!s.Boarded(a)))return false;
                SetOceanAffiliation(s,realm.getID().ToString(CultureInfo.InvariantCulture));
                complete=true;
                return true;
            } finally {
                if(!complete){
                    s.Pirate=true;Write(s.Data,"pirate",1);
                    foreach(var a in joining)DetachFromLand(a);
                    var neutral=LandlessRealm(s.Actor);
                    if(neutral!=null)SetOceanAffiliation(s,neutral.getID().ToString(CultureInfo.InvariantCulture));
                }
            }
        }
    }
}

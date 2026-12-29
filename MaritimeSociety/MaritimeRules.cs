using System;
using System.Collections.Generic;
using System.Globalization;

namespace MaritimeSociety
{
    public enum VesselClass { Fishing, Transport, Trade, Warship }
    public enum VoteKind { Ordinary, ShipRoute, Mutiny, Petition }
    public enum Motion { Depart, Destination, Passenger, Return, Speed }
    public enum PiratePolicy { Hostile, Tolerant, Friendly }

    // Holds destinations only. Pathfinding, passenger manifests and cargo stay with their native owners.
    public sealed class VoyagePlan
    {
        public sealed class Stop
        {
            public readonly int X, Y;
            public readonly Motion Purpose;
            internal Stop(int x,int y,Motion purpose){X=x;Y=y;Purpose=purpose;}
            public bool Near(int x,int y,int radius) => Math.Abs(X-x)<=radius && Math.Abs(Y-y)<=radius;
            public override string ToString() => string.Format(CultureInfo.InvariantCulture,"{0},{1},{2}",X,Y,(int)Purpose);
        }
        readonly List<Stop> stops=new List<Stop>();
        public Stop First => stops.Count==0?null:stops[0];
        public int Count => stops.Count;
        public void Clear() => stops.Clear();
        public void Complete() {if(stops.Count!=0)stops.RemoveAt(0);}
        public bool Offer(int x,int y,Motion purpose) {
            if(x<0||y<0||(purpose!=Motion.Destination&&purpose!=Motion.Passenger&&purpose!=Motion.Return))return false;
            int existing=stops.FindIndex(stop=>stop.Near(x,y,0));
            if(existing>=0&&stops[existing].Purpose==purpose)return existing==0;
            if(purpose==Motion.Return)stops.RemoveAll(stop=>stop.Purpose==Motion.Return);
            if(existing>=0)stops.RemoveAll(stop=>stop.Near(x,y,0));
            if(stops.Count>=5)return false;
            var goal=new Stop(x,y,purpose);
            int index=stops.FindIndex(stop=>stop.Purpose==Motion.Return);
            if(purpose==Motion.Passenger)index=stops.FindIndex(stop=>stop.Purpose!=Motion.Passenger);
            if(index<0)index=stops.Count;
            stops.Insert(index,goal);
            return index==0;
        }
        public override string ToString() => string.Join(";",stops);
        public void Restore(string saved,int width,int height) {
            Clear();
            if(string.IsNullOrEmpty(saved)||saved.Length>160)return;
            foreach(string row in saved.Split(';')) {
                var part=row.Split(',');
                if(part.Length!=3||!int.TryParse(part[0],out int x)||!int.TryParse(part[1],out int y)||
                   !int.TryParse(part[2],out int purpose)||x<0||x>=width||y<0||y>=height||
                   purpose<(int)Motion.Destination||purpose>(int)Motion.Return||Count>=5) {Clear();return;}
                Offer(x,y,(Motion)purpose);
            }
            if(ToString()!=saved)Clear();
        }
    }

    // One policy owner both the native adapter and offline contracts use.
    public static class MaritimeRules
    {
        public static int Crew(VesselClass type) =>
            type == VesselClass.Fishing ? 0 : type == VesselClass.Transport ? 2 : type == VesselClass.Trade ? 4 : 6;
        public static int Timber(VesselClass type) =>
            type == VesselClass.Fishing ? 4 : type == VesselClass.Transport ? 8 : type == VesselClass.Trade ? 12 : 18;
        public static int Metal(VesselClass type) =>
            type == VesselClass.Warship ? 4 : type == VesselClass.Trade ? 1 : 0;
        public static int Work(VesselClass type, bool qualifiedWaiting) => Work(type, qualifiedWaiting, 0);
        public static int Work(VesselClass type, bool qualifiedWaiting, int builderXP) {
            int work = (type == VesselClass.Fishing ? 20 : type == VesselClass.Transport ? 40 : type == VesselClass.Trade ? 60 : 80)
                * (qualifiedWaiting ? 3 : 4) / 4;
            return work - work * Math.Min(20, Math.Max(0, builderXP)) / 100;
        }
        public static int Cooldown(bool qualifiedWaiting) => qualifiedWaiting ? 75 : 150;
        public static int Wage(int law, bool captain) =>
            law <= 0 ? 0 : law == 1 ? (captain ? 2 : 1) : (captain ? 3 : 2);
        public static bool AcceptsWork(int wage,bool captain,int xp,int savings,int unpaid) {
            if(wage<=0)return false;
            // A veteran with savings can decline a standard offer from a ship in arrears.
            return wage>Wage(1,captain)||unpaid<2||xp<4||savings<wage*4;
        }
        // A larger but bounded civilian reserve; employment still requires the native safe/idle admission.
        public static int LaborBudget(int population) => Math.Max(1, Math.Min(120, population / 3));
        public static int VesselSeats(VesselClass kind)=>1+Crew(kind);
        // One home fleet across native docks, OceanBox and coastal yards. Do not
        // commission another hull of a class waiting for its captain. A qualified
        // resident can support expansion, but never exceed the existing labor budget.
        public static bool CanCommission(VesselClass kind,int population,int localKind,int localVacant,
            int existingSeats,int worldKind,int worldVacant,bool qualified,int policy)
        {
            if(population<8||localKind<0||localVacant!=0||existingSeats<0||
                (long)existingSeats+VesselSeats(kind)>LaborBudget(population))return false;
            int divisor=policy<=0?100:policy>=2?45:65;
            if(localKind>=1+population/divisor)return false;
            // A first hull may commission before a nomination when the world is not
            // saturated with the same vacant class; never use this exception for growth.
            return qualified||localKind==0&&policy>0&&(worldKind<2||(long)worldVacant*2<worldKind);
        }
        public static float Speed(VesselClass type, bool captainAboard, bool atPort, int crewAboard,
            int captainLevel, float crewLevel, float votedSpeed)
        {
            if (!captainAboard) return atPort ? 0f : .5f;
            int required = Crew(type);
            if(required>0&&crewAboard<=0)return .5f;
            float fullness = required == 0 ? 1f : Math.Min(1f, Math.Max(0, crewAboard) / (float)required);
            float skill = Math.Min(.12f, Math.Max(0, captainLevel - 1) * .012f) +
                Math.Min(.08f, Math.Max(0, crewLevel - 1) * .008f);
            return Math.Min(1.25f, Math.Max(.4f, (.65f + .35f * fullness + skill) *
                Math.Min(1.1f, Math.Max(.65f, votedSpeed))));
        }
        // One small maintenance loss per simulated interval. No catch-up burst after
        // a paused, unloaded or heavily populated world; an assigned officer stops wear.
        public const int UnstaffedHullInterval = 30;
        public const int UnstaffedHullPercent = 5;
        public const int SafeHarborRadius = 3;
        public const int FishingMooringRadius = 2;
        public const int OfficerReturnGrace = 600;
        public static int HarborArrivalLimit(int candidates) => candidates<=0?0:Math.Min(5,1+candidates/2);
        public static bool HarborHasRoom(int candidates,int promised) => promised<HarborArrivalLimit(candidates);
        // Keep an offboard officer through ordinary shore activity. Only a long
        // absence with no actual return journey expires a live appointment.
        public static bool RetainOfficer(int now,bool valid,bool aboard,bool pending,ref int since)
        {
            if(!valid){since=0;return false;}
            if(aboard||pending){since=0;return true;}
            if(since<=0||since>now)since=Math.Max(1,now);
            return now-since<OfficerReturnGrace;
        }
        public static bool ProtectFromWear(bool harbor,bool assigned) => harbor||assigned;
        // Use separate clocks so time at anchor can never accrue a damage tick.
        public static int HarborRepair(int now,bool resting,int hp,int maximum,ref int next)
        {
            if(!resting||hp<=0||hp>=maximum){next=0;return 0;}
            if(next<=0||next>now+30){next=now+30;return 0;}
            if(now<next)return 0;
            next=now+30;
            return Math.Min(maximum-hp,Math.Max(1,maximum/50));
        }
        public static bool IndependentWork(int misses,bool pirate,bool waiting,bool docked,int hp,int maximum) =>
            IndependentWork(misses,pirate,waiting,docked,hp,maximum,false);
        public static bool IndependentWork(int misses,bool pirate,bool waiting,bool docked,int hp,int maximum,bool hiringOpportunity) =>
            misses>=(docked&&hiringOpportunity?8:5)&&!pirate&&!waiting&&hp>0&&(!docked||hp>=maximum*.8);
        public static bool CanSeekNewRealm(int misses,bool triedLocal,bool localAvailable,
            bool vacant,bool empty,bool inDanger,bool destination) =>
            misses>=12&&(triedLocal||!localAvailable)&&vacant&&empty&&!inDanger&&destination;
        public static int UnstaffedHullDamage(int now,bool assigned,int maxHealth,ref int next)
        {
            if(assigned){next=0;return 0;}
            if(next<=0||next>now+UnstaffedHullInterval){next=now+UnstaffedHullInterval;return 0;}
            if(now<next)return 0;
            next=now+UnstaffedHullInterval;
            return Math.Max(1,(int)(((long)Math.Max(0,maxHealth)*UnstaffedHullPercent+99)/100));
        }
        public static bool CanDepart(bool captainAboard) => captainAboard;
        public static bool CanDepart(VesselClass type, bool captainAboard, int aboard) =>
            CanDepart(captainAboard);
        // Earned hull experience reduces incoming damage, not maximum/current health.
        // Cap at 20%; keep positive damage positive and native integral hits at least one.
        public static float HullResistance(int xp) => Math.Min(40,Math.Max(0,xp))*.005f;
        public static float HullDamage(float damage,int xp) {
            if(float.IsNaN(damage)||float.IsInfinity(damage)||damage<=0||xp<=0)return damage;
            float adjusted=damage*(1f-HullResistance(xp));
            return damage>=1f?Math.Max(1f,adjusted):adjusted;
        }
        public static int SailingSkill(int level, int xp) => Math.Max(1,level) + Math.Min(5,Math.Max(0,xp)/4);
        // Assess the proposal independently. A recommendation changes the weights, never the ballots.
        public static bool Supports(Motion motion, int happiness, int unpaid, int missing, int experience) {
            int threshold = motion == Motion.Return ? 10 : motion == Motion.Passenger ? 24 :
                motion == Motion.Speed ? 45 : motion == Motion.Depart ? 28 : 32;
            int pressure = Math.Min(20, Math.Max(0, unpaid) * 4) + Math.Max(0,missing) * 2;
            return happiness + Math.Min(8,Math.Max(0,experience)/3) >=
                threshold + (motion == Motion.Return ? -pressure : pressure);
        }
        public static bool ShipSupports(Motion motion, int missing, int unpaid, int hullXP) =>
            motion == Motion.Return || motion == Motion.Passenger ||
            (unpaid < 4 && (motion != Motion.Speed || missing <= Math.Min(2, hullXP/10)));
        // Only an opposing strict majority can reopen a decision. A tie leaves it in force.
        public static bool Decide(double support, bool previouslyApproved) =>
            support > 50.00001 || (previouslyApproved && support >= 49.99999);
        public static int MovementSteps(float multiplier, ref float credit) {
            if (multiplier <= 0) { credit = 0; return 0; }
            credit += Math.Min(1.25f, multiplier);
            int steps = (int)credit;
            credit -= steps;
            return steps;
        }
        public static bool CanTrade(PiratePolicy policy) => policy != PiratePolicy.Hostile;
        // Changing allegiance uses the same franchise in either direction. Passengers never vote.
        public static bool WantsToJoin(PiratePolicy policy,int wage,int happiness,int arrears) =>
            CanTrade(policy) && wage>0 && happiness < 40 + (policy==PiratePolicy.Friendly?15:0)
                + Math.Min(15,Math.Max(0,arrears)*5) + 5*(wage-1);
        public static bool CanPetition(VesselClass kind,int aboard,bool shipYes,bool captainYes,int supporters,bool successor) =>
            kind!=VesselClass.Fishing && aboard>0 && supporters>0 && supporters<=aboard &&
            (captainYes || (successor && supporters>=2)) &&
            Passes(VoteKind.Petition,aboard,shipYes,captainYes,supporters);
        // A single application, not a proposal to change the realm's pirate law.
        public static float PetitionScore(PiratePolicy policy,bool funded,bool local,float coast,float outlook) =>
            !funded||!CanTrade(policy) ? -1f : (policy==PiratePolicy.Friendly ? .35f : -.15f)
                + (local ? .20f : 0f) + .35f*coast + .30f*outlook;
        public static bool AcceptPetition(int yes,int seats) => seats>0 && yes<=seats && yes>seats/2;
        public static bool MutinyAllowed(VesselClass type,int present,bool captainYes,int supporters,bool consentingSuccessor) =>
            type!=VesselClass.Fishing && (captainYes||consentingSuccessor) &&
            Passes(VoteKind.Mutiny,present,true,captainYes,supporters);
        // Every voter has a fixed share in a vote; captain/ship alone cannot pass a mutiny.
        public static double YesWeight(VoteKind kind, int crewPresent, bool ship, bool captain,
            int crewYes, bool kingPresent = false, bool kingYes = false)
        {
            crewPresent = Math.Max(0, crewPresent);
            crewYes = Math.Min(crewPresent, Math.Max(0, crewYes));
            double s, c, crew;
            bool allegiance = kind == VoteKind.Mutiny || kind == VoteKind.Petition;
            if (allegiance) { s = 20; c = 30; crew = 50; }
            else if (kind == VoteKind.ShipRoute) { s = 49; c = 51 * 26d / 75; crew = 51 * 49d / 75; }
            else { s = 25; c = 26; crew = 49; }
            if (crewPresent == 0 && !allegiance) { c += crew; crew = 0; }
            double yes = (ship ? s : 0) + (captain ? c : 0) + (crewPresent == 0 ? 0 : crew * crewYes / crewPresent);
            // A passenger has no vote on allegiance.
            return LeadershipVote(kind,yes,kingPresent?1:0,kingYes&&kingPresent?1:0);
        }
        public static int LeadershipRank(bool king,bool villageLeader)=>king?3:villageLeader?1:0;
        public static double LeadershipVote(VoteKind kind,double councilYes,int leadershipTotal,int leadershipYes)
        {
            if(leadershipTotal<=0||kind==VoteKind.Mutiny||kind==VoteKind.Petition)return councilYes;
            return councilYes*.51+49d*Math.Max(0,Math.Min(leadershipTotal,leadershipYes))/leadershipTotal;
        }
        public static bool Passes(VoteKind kind, int crewPresent, bool ship, bool captain,
            int crewYes, bool kingPresent = false, bool kingYes = false) =>
            (kind != VoteKind.Mutiny || crewPresent > 0) &&
            YesWeight(kind, crewPresent, ship, captain, crewYes, kingPresent, kingYes) > 50.00001;
        public static int Preference(int level, int maritimeExperience, bool qualified, int loyalty, int money, int distance) =>
            (qualified ? 1000 : 0) + Math.Min(100, Math.Max(0, maritimeExperience)) * 3 +
            Math.Min(50, Math.Max(0, level)) * 5 + Math.Min(100, Math.Max(0, loyalty)) / 10 -
            Math.Min(50, Math.Max(0, money) / 100) - Math.Min(200, Math.Max(0, distance));
    }
}

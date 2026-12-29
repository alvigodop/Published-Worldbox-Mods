using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        static Func<Actor,City,bool> nativeSafeResident;
        static Func<Actor,bool> nativeIdle;
        static Func<WorldTile,bool> nativeWalkable;
        static Func<Kingdom,int> treasuryBalance, treasuryReserve;
        static Action<Kingdom,int> treasuryChange;
        static MethodInfo parliamentClans, policyGet, policyAdd, policyInit, policyValueMethod, walletMove, payrollHold;
        static FieldInfo payrollPaying;
        static PropertyInfo payrollBlocked;
        static Func<bool> payrollReady;
        static object sharedLedger;
        static Type policyType;
        const string CaptainWageLaw="ms_pol_captain_wage", CrewWageLaw="ms_pol_crew_wage", BuilderWageLaw="ms_pol_builder_wage",
            PirateLaw="ms_pol_pirate_policy", CommissionLaw="ms_pol_fleet_commission";
        static Type RequiredType(string name) => AccessTools.TypeByName(name)??throw new TypeLoadException(name);
        static MethodInfo Required(Type t,string n,params Type[] p) => AccessTools.DeclaredMethod(t,n,p)??throw new MissingMethodException(t.FullName,n);
        static T Static<T>(Type t,string method,params Type[] args) where T:class =>
            (T)(object)Delegate.CreateDelegate(typeof(T),Required(t,method,args));

        static void BindProviders()
        {
            // Existing CivMind/civilian admission owner, not a competing labor eligibility engine.
            var admission=RequiredType("DivineDynasties.CivilianEmployment.NativeResidentAdmission");
            nativeSafeResident=Static<Func<Actor,City,bool>>(admission,"SafeResident",typeof(Actor),typeof(City));
            nativeIdle=Static<Func<Actor,bool>>(admission,"Idle",typeof(Actor));
            nativeWalkable=Static<Func<WorldTile,bool>>(RequiredType("DivineDynasties.CivilianEmployment.NativeResidentDestination"),"Walkable",typeof(WorldTile));
            var treasury=RequiredType("DiplomacyOverhaul.Treasury");
            treasuryBalance=Static<Func<Kingdom,int>>(treasury,"Get",typeof(Kingdom));
            treasuryReserve=Static<Func<Kingdom,int>>(treasury,"Reserve",typeof(Kingdom));
            treasuryChange=Static<Action<Kingdom,int>>(treasury,"Add",typeof(Kingdom),typeof(int));
            var policy=RequiredType("DiplomacyOverhaul.Policies");
            policyType=RequiredType("DiplomacyOverhaul.Policy");
            policyGet=Required(policy,"Get",typeof(string));policyAdd=Required(policy,"Add",policyType);
            policyInit=Required(policy,"Init");policyValueMethod=Required(policyType,"Get",typeof(Kingdom));
            parliamentClans=Required(RequiredType("DiplomacyOverhaul.Parliament"),"Clans",typeof(Kingdom));
            BindPetitions();
            var cash=RequiredType("DivineDynasties.CivicPayroll.CashSettlementAuthority");
            payrollPaying=AccessTools.Field(cash,"Paying")??throw new MissingFieldException(cash.FullName,"Paying");
            payrollBlocked=AccessTools.Property(cash,"Blocked")??throw new MissingMemberException(cash.FullName,"Blocked");
            payrollReady=Static<Func<bool>>(cash,"WorldReady");
            payrollHold=Required(cash,"Hold",typeof(Exception));
            sharedLedger=(AccessTools.Field(cash,"Ledger")??throw new MissingFieldException(cash.FullName,"Ledger")).GetValue(null);
            walletMove=Required(sharedLedger.GetType(),"Move",typeof(int),typeof(Func<bool>),typeof(Func<int>),typeof(Func<int>),
                typeof(Action<int>),typeof(Action<int>),typeof(int),typeof(int));
        }
        static void RegisterPolicies()
        {
            owner.Patch(policyInit,postfix:new HarmonyMethod(typeof(Main),nameof(AfterPoliciesInit)));
            AfterPoliciesInit();
        }
        static void AfterPoliciesInit()
        {
            RegisterLaw(CaptainWageLaw,"Captain remuneration","Unpaid","Standard","High","Domestic");
            RegisterLaw(CrewWageLaw,"Crew remuneration","Unpaid","Standard","High","Domestic");
            RegisterLaw(BuilderWageLaw,"Shipbuilder remuneration","Unpaid","Standard","High","Domestic");
            RegisterLaw(CommissionLaw,"Fleet commissioning","Conservative","Balanced","Expansive","Domestic");
            RegisterLaw(PirateLaw,"Pirate treatment","Hostile","Tolerant","Friendly","Diplomacy");
        }
        static void RegisterLaw(string id,string label,string first,string second,string third,string tab)
        {
            if(policyGet.Invoke(null,new object[]{id})!=null)return;
            object policy=Activator.CreateInstance(policyType);
            void Field(string name,object value) {
                var f=AccessTools.Field(policyType,name)??throw new MissingFieldException(policyType.FullName,name);
                f.SetValue(policy,value);
            }
            Field("id",id);Field("tab",Enum.Parse(RequiredType("DiplomacyOverhaul.PolicyTab"),tab));
            Field("axis",Enum.Parse(RequiredType("DiplomacyOverhaul.PolicyAxis"),"Central"));
            Field("count",3);Field("icon","ui/Icons/iconMoney");Field("threshold",.5f);
            policyAdd.Invoke(null,new[]{policy});
            Text(id,label);Text(id+"_0",first);Text(id+"_1",second);Text(id+"_2",third);
            Text(id+"_desc",label+" for Maritime Society.");
        }
        static int Law(Kingdom realm,string key)
        {
            if(realm?.data==null)return 1;
            var policy=policyGet.Invoke(null,new object[]{key});
            return policy==null?1:Math.Min(2,Math.Max(0,(int)policyValueMethod.Invoke(policy,new object[]{realm})));
        }
        static int CaptainWage(Kingdom realm)=>MaritimeRules.Wage(Law(realm,CaptainWageLaw),true);
        static int CrewWage(Kingdom realm)=>MaritimeRules.Wage(Law(realm,CrewWageLaw),false);
        static int BuilderWage(Kingdom realm)=>MaritimeRules.Wage(Law(realm,BuilderWageLaw),false);
        static int FleetPolicy(Kingdom realm)=>Law(realm,CommissionLaw);
        static PiratePolicy Treatment(Kingdom realm)=>(PiratePolicy)Law(realm,PirateLaw);
        static int Spendable(Kingdom realm)
        {
            if(realm==null||!realm.isAlive()||!realm.isCiv())return 0;
            return Math.Max(0,treasuryBalance(realm)-Math.Max(0,treasuryReserve(realm)));
        }
        static Actor AppointingAuthority(City city,VesselClass kind)
        {
            if(!ExactCity(city))return null;
            if(kind==VesselClass.Fishing&&Current(city.leader))return city.leader;
            var realm=Native.Realm(city);
            // Existing Parliament supplies the ruling voices, including non-monarchical regimes.
            var voices=parliamentClans.Invoke(null,new object[]{realm}) as IEnumerable;
            if(voices!=null)foreach(var pc in voices) {
                if(pc==null)continue;
                var t=pc.GetType();var ruling=AccessTools.Field(t,"ruling");
                if(ruling==null||!(bool)ruling.GetValue(pc))continue;
                var voice=AccessTools.Field(t,"voice")?.GetValue(pc) as Actor;
                if(Current(voice)&&ReferenceEquals(voice.kingdom,realm))return voice;
            }
            return Current(realm.king)&&ReferenceEquals(realm.king.kingdom,realm)?realm.king:null;
        }
        static bool Pay(Actor worker,Kingdom realm,int wage,Actor pirateShip=null)
        {
            if(wage<=0||!Current(worker)||!payrollReady()||(bool)payrollBlocked.GetValue(null,null))return false;
            if(pirateShip==null&&(realm==null||!realm.isAlive()||!realm.isCiv()||!ReferenceEquals(worker.kingdom,realm)))return false;
            if(pirateShip!=null&&!Current(pirateShip))return false;
            var capturedWorker=Native.Data(worker);var capturedEpoch=epoch;
            Func<bool> owns=()=>ReferenceEquals(Native.Epoch(World.world),capturedEpoch)&&Current(worker)&&ReferenceEquals(Native.Data(worker),capturedWorker)&&
                (pirateShip==null?realm.isAlive()&&ReferenceEquals(worker.kingdom,realm):Current(pirateShip));
            Func<int> read=()=>pirateShip==null?treasuryBalance(realm):pirateShip.money;
            Action<int> debit=n=>{if(pirateShip==null)treasuryChange(realm,n);else pirateShip.addMoney(n);};
            int reserve=pirateShip==null?Math.Max(0,treasuryReserve(realm)):0;
            if(reserve>99999||read()<=reserve)return false;
            payrollPaying.SetValue(null,true);
            try {
                var status=walletMove.Invoke(sharedLedger,new object[]{wage,owns,read,(Func<int>)(()=>worker.money),
                    debit,(Action<int>)(n=>worker.addMoney(n)),99999,reserve});
                if(status?.ToString()=="Hold")payrollHold.Invoke(null,new object[]{null});
                return status?.ToString()=="Transferred";
            }catch(Exception e){payrollHold.Invoke(null,new object[]{e});return false;}
            finally{payrollPaying.SetValue(null,false);}
        }
    }
}

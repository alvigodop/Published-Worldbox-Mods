using System;
using ai.behaviours;
using HarmonyLib;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    // First observed native city muster only. Not recurring pay, combat rewards or automatic recruitment.
    [HarmonyPatch(typeof(BehCheckCityActorArmyGroup),nameof(BehCheckCityActorArmyGroup.execute),new[]{typeof(Actor)})]
    internal static class CivicMusterPay
    {
        internal const string Attempt = "dd.civic_first_muster_attempt.v1";
        private const int Wage = 1;
        private static int logged;
        private sealed class Witness
        {
            internal Actor Worker;
            internal ActorData Data;
            internal long ActorId,RealmId,ArmyId;
            internal City City;
            internal Kingdom Realm;
            internal KingdomData RealmData;
            internal Army Formation;
            internal ArmyData FormationData;
            internal MapStats Epoch;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(Actor __0,out Witness __state)
        {
            __state=null;
            if (CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady()) return;
            try { __state=Admit(__0); }
            catch (Exception error) { CashSettlementAuthority.Hold(error); }
        }

        private static Witness Admit(Actor actor)
        {
            if (actor?.data==null || actor.army!=null || !actor.isAlive() || !actor.isWarrior() ||
                !actor.isKingdomCiv() || actor.money<0 || actor.money>=VerifiedWalletTransfer.NativeCashCap ||
                Marked(actor)) return null;
            var city=actor.city;
            var realm=city?.kingdom;
            var army=city?.army;
            if (realm?.data==null || army?.data==null) return null;
            var pending=new Witness {
                Worker=actor,Data=actor.data,ActorId=actor.getID(),City=city, Realm=realm,
                RealmData=realm.data, RealmId=realm.getID(), Formation=army,FormationData=army.data,ArmyId=army.getID(),Epoch=World.world.map_stats
            };
            if (!Owns(pending,false) || !army.isGroupInCityAndHaveLeader() || !ActiveLaw(pending)) return null;
            return pending;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Actor __0,BehResult __result,bool __runOriginal,ref Witness __state)
        {
            var w=__state;__state=null;
            if (!__runOriginal || __result!=BehResult.Continue || w==null || !ReferenceEquals(w.Worker,__0) ||
                CashSettlementAuthority.Blocked) return;
            try
            {
                if (!Owns(w,true) || Marked(w.Worker) || !ActiveLaw(w)) return;
                int balance=ParliamentaryPayroll.TreasuryBalance(w.Realm);
                int floor=ParliamentaryPayroll.TreasuryReserve(w.Realm);
                int cash=w.Worker.money;
                if (floor<0 || balance>VerifiedWalletTransfer.NativeCashCap || balance<=floor ||
                    cash<0 || cash>=VerifiedWalletTransfer.NativeCashCap) return;

                CashSettlementAuthority.Paying=true;
                try
                {
                    // Persist an exact attempt before the irreversible native writes. A failed or
                    // uncertain attempt is never reissued on discharge/re-enlistment/save/load.
                    w.Worker.data.set(Attempt,true);
                    if (!Owns(w,true) || !Marked(w.Worker) || !ActiveLaw(w))
                    { CashSettlementAuthority.Hold(null); return; }
                    var settled=CashSettlementAuthority.Ledger.Move(Wage,()=>Owns(w,true) && Marked(w.Worker),
                        ()=>ParliamentaryPayroll.TreasuryBalance(w.Realm),()=>w.Worker.money,
                        n=>ParliamentaryPayroll.TreasuryAdjust(w.Realm,n),w.Worker.addMoney,
                        donorReserve:floor);
                    if (settled==VerifiedWalletTransfer.Status.Hold)
                        CashSettlementAuthority.Hold(null);
                    if (settled==VerifiedWalletTransfer.Status.Transferred && ++logged<=12)
                        Debug.Log("[CivicPayroll] first native muster army="+w.ArmyId+" actor="+w.ActorId+
                            " royal_treasury="+balance+"->"+ParliamentaryPayroll.TreasuryBalance(w.Realm)+
                            " personal_cash="+cash+"->"+w.Worker.money);
                }
                finally {CashSettlementAuthority.Paying=false;}
            }
            catch (Exception error) {CashSettlementAuthority.Hold(error);}
        }

        private static bool Marked(Actor a) {a.data.get(Attempt,out bool v,false); return v;}
        private static bool ActiveLaw(Witness w) =>
            ParliamentaryPayroll.EffectiveSponsor(w.Realm)==ExtractionWageSponsor.RoyalTreasury &&
            ParliamentaryPayroll.TreasuryBound;

        private static bool Owns(Witness w,bool attached) =>
            CashSettlementAuthority.WorldReady() && ReferenceEquals(World.world.map_stats,w.Epoch) &&
            w.ActorId>0 && w.RealmId>0 && w.ArmyId>0 &&
            ReferenceEquals(World.world.units.get(w.ActorId),w.Worker) &&
            ReferenceEquals(World.world.kingdoms.get(w.RealmId),w.Realm) &&
            ReferenceEquals(World.world.armies.get(w.ArmyId),w.Formation) &&
            ReferenceEquals(w.Worker.data,w.Data) && ReferenceEquals(w.Realm.data,w.RealmData) &&
            ReferenceEquals(w.Formation.data,w.FormationData) &&
            w.Worker.isAlive() && w.Worker.isWarrior() && w.Worker.isKingdomCiv() &&
            w.City.isAlive() && w.Realm.isAlive() && w.Formation.isAlive() &&
            ReferenceEquals(w.Worker.city,w.City) && ReferenceEquals(w.Worker.kingdom,w.Realm) &&
            ReferenceEquals(w.City.kingdom,w.Realm) && ReferenceEquals(w.City.army,w.Formation) &&
            ReferenceEquals(w.Formation.getCity(),w.City) && ReferenceEquals(w.Formation.getKingdom(),w.Realm) &&
            (attached ? ReferenceEquals(w.Worker.army,w.Formation) : w.Worker.army==null);
    }
}


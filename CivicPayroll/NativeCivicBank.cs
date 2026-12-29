using System;
using System.Reflection;
using NeoModLoader;
using NeoModLoader.api;

namespace DivineDynasties.CivicPayroll
{
    // Read-only contract for a fresh selected-actor observation. All bank
    // operation authority and ledger format remain private to their owner.
    public static class CivicBankObservation
    {
        public static bool TryReadHomeBank(Actor actor, out long realmId, out int deposited, out int owed)
        {
            realmId = 0;
            deposited = owed = 0;
            if (actor == null || !CivicPayrollMod.HasCivicBanking() || CashSettlementAuthority.Blocked)
                return false;

            Kingdom home = actor.kingdom;
            if (!NativeCivicBank.Snapshot(home, actor, out var account) ||
                !ReferenceEquals(home, actor.kingdom))
                return false;

            realmId = home.getID();
            deposited = account.Claim;
            owed = account.Debt;
            return true;
        }
    }

    // Additive consumer-only integration lane: explicit reviewed caller required; no gameplay trigger yet.
    internal static class NativeCivicBank
    {
        private const string Key = "dd.civic_bank.v1";
        private const string FirstContactUid = "DRIFTAI_WORLDBOX_FIRST_CONTACT";
        private static bool searched, politySearched;
        private static Func<Kingdom,bool> polity;
        private static Func<Kingdom,Kingdom,bool> knows;

        internal static VerifiedWalletTransfer.Status Person(Kingdom bank, Actor actor, BankOperation op, int amount)
        {
            if (!CivicPayrollMod.HasCivicBanking() || !Config.paused || CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady() ||
                !RealmCurrent(bank) || !ActorCurrent(actor) || !ValidAmount(amount) ||
                ((op == BankOperation.Borrow || op == BankOperation.Deposit) && !ReferenceEquals(actor.kingdom, bank)))
                return VerifiedWalletTransfer.Status.Invalid;
            var home=actor.kingdom; var actorData=actor.data; var bankData=bank.data; var world=World.world.map_stats;
            bool Owns() => CashSettlementAuthority.WorldReady() && ReferenceEquals(World.world.map_stats,world) &&
                RealmCurrent(bank) && ReferenceEquals(bank.data,bankData) && ActorCurrent(actor) &&
                ReferenceEquals(actor.data,actorData) && ReferenceEquals(actor.kingdom,home);
            return Guarded(() => {
                var old=BankBook.Parse(Read(bank));
                var next=BankPlan.Person(old,op,actor.getID(),amount);
                int before=actor.money;
                bool incoming=op == BankOperation.Deposit || op == BankOperation.Repay;
                int after=before + (incoming ? -amount : amount);
                if (next == null || before < 0 || before > BankBook.Limit || after < 0 || after > BankBook.Limit)
                    return VerifiedWalletTransfer.Status.Invalid;
                var book=Book(bank,old,next);
                var wallet=BankEndpoint.Wallet(() => actor.money, actor.addMoney, before, after);
                return Execute(amount,Owns,incoming?wallet:book,incoming?book:wallet);
            });
        }

        private static VerifiedWalletTransfer.Status Realm(Kingdom lender, Kingdom borrower, BankOperation op, int amount)
        {
            if (!CivicPayrollMod.HasCivicBanking() || !Config.paused || CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady() || !RealmCurrent(lender) ||
                !RealmCurrent(borrower) || ReferenceEquals(lender,borrower) || !ValidAmount(amount) ||
                (op != BankOperation.LendRealm && op != BankOperation.RepayRealm) || !RealmEligible(lender,borrower))
                return VerifiedWalletTransfer.Status.Invalid;
            var lenderData=lender.data; var borrowerData=borrower.data; var world=World.world.map_stats;
            bool Owns() => CashSettlementAuthority.WorldReady() && ReferenceEquals(World.world.map_stats,world) &&
                RealmCurrent(lender) && RealmCurrent(borrower) && ReferenceEquals(lender.data,lenderData) &&
                ReferenceEquals(borrower.data,borrowerData) && RealmEligible(lender,borrower);
            return Guarded(() => {
                var a=BankBook.Parse(Read(lender)); var b=BankBook.Parse(Read(borrower));
                if (!BankPlan.Realm(a,b,lender.getID(),borrower.getID(),op,amount,out var afterA,out var afterB))
                    return VerifiedWalletTransfer.Status.Invalid;
                var eA=Book(lender,a,afterA); var eB=Book(borrower,b,afterB);
                bool loan=op == BankOperation.LendRealm;
                return Execute(amount,Owns,loan?eA:eB,loan?eB:eA);
            });
        }

        internal sealed class Readback
        {
            internal readonly int Wallet, Claim, Debt, Reserve;
            private readonly string exact;
            private readonly ActorData person;
            private readonly KingdomData realm;
            internal Readback(Actor a, Kingdom k, BankBook b)
            {
                Wallet=a.money; Claim=b.At(BankBook.Key('D',a.getID())); Debt=b.At(BankBook.Key('P',a.getID()));
                Reserve=b.Cash; exact=b.Encode(); person=a.data; realm=k.data;
            }
            internal bool Same(Readback b) => b!=null && b.Wallet==Wallet && b.exact==exact &&
                ReferenceEquals(person,b.person) && ReferenceEquals(realm,b.realm);
        }

        internal static bool Snapshot(Kingdom realm, Actor actor, out Readback snapshot)
        {
            snapshot=null;
            if (!CashSettlementAuthority.WorldReady() || !ActorCurrent(actor) || !RealmCurrent(realm)) return false;
            try { snapshot=new Readback(actor,realm,BankBook.Parse(Read(realm))); return true; }
            catch (FormatException) { return false; }
        }

        internal static bool CanPerson(Kingdom realm,Actor actor,BankOperation op,int amount)
        {
            if (!CashSettlementAuthority.WorldReady() || !RealmCurrent(realm) || !ActorCurrent(actor) || !ValidAmount(amount) ||
                ((op == BankOperation.Deposit || op == BankOperation.Borrow) && actor.kingdom != realm)) return false;
            int result=actor.money+((op==BankOperation.Deposit||op==BankOperation.Repay)? -amount : amount);
            try { return result>=0 && result<=BankBook.Limit &&
                BankPlan.Person(BankBook.Parse(Read(realm)),op,actor.getID(),amount)!=null; }
            catch (FormatException) { return false; }
        }

        internal static bool ConstitutionalKing(Actor a) => ActorCurrent(a) && RealmCurrent(a.kingdom) &&
            a.isKing() && ReferenceEquals(a.kingdom.king,a);

        internal static bool QuoteRealm(Kingdom lender, Kingdom borrower, BankOperation op, int amount, out string exact)
        {
            exact=null;
            if (!RealmEligible(lender,borrower)) return false;
            try
            {
                var a=BankBook.Parse(Read(lender)); var b=BankBook.Parse(Read(borrower));
                if (!BankPlan.Realm(a,b,lender.getID(),borrower.getID(),op,amount,out _,out _)) return false;
                exact=a.Encode()+"|"+b.Encode();
                return true;
            }
            catch (FormatException) { return false; }
        }

        internal static bool RealmEligible(Kingdom a,Kingdom b) => CashSettlementAuthority.WorldReady() &&
            RealmCurrent(a) && RealmCurrent(b) && !ReferenceEquals(a,b) &&
            HasRealmPolicy() && Eligible(a) && Eligible(b) && Known(a,b);

        internal sealed class RealmOffer
        {
            internal readonly Actor Receiver;
            internal readonly string Text;
            internal readonly CivicBankApproval Once;
            internal RealmOffer(Actor receiver,string text,CivicBankApproval once)
            { Receiver=receiver;Text=text;Once=once; }
        }

        internal static RealmOffer ArmRealm(Actor sender, Kingdom other, BankOperation op, int amount, double now)
        {
            if (!CivicPayrollMod.HasCivicBanking() || !Config.paused || !ConstitutionalKing(sender) ||
                !ReferenceEquals(SelectedUnit.unit,sender) || !RealmCurrent(other) || !ConstitutionalKing(other.king) ||
                !QuoteRealm(sender.kingdom,other,op,amount,out var terms)) return null;
            var lender=sender.kingdom; var borrower=other; var recipient=other.king;
            var firstData=lender.data; var secondData=borrower.data; var epoch=World.world.map_stats;
            var firstActor=sender.data; var secondActor=recipient.data;
            string label=(op==BankOperation.LendRealm ? "Reserve loan" : "Principal repayment")+" "+amount+" coins\n"+
                "Lender: "+lender.data.name+" #"+lender.getID()+" | Borrower: "+borrower.data.name+" #"+borrower.getID();
            var once=new CivicBankApproval(now,() => CashSettlementAuthority.WorldReady() && Config.paused &&
                ReferenceEquals(World.world.map_stats,epoch) && ReferenceEquals(SelectedUnit.unit,recipient) &&
                ConstitutionalKing(recipient) && ConstitutionalKing(sender) && ReferenceEquals(sender.kingdom,lender) &&
                ReferenceEquals(recipient.kingdom,borrower) && ReferenceEquals(firstData,lender.data) &&
                ReferenceEquals(secondData,borrower.data) && ReferenceEquals(firstActor,sender.data) &&
                ReferenceEquals(secondActor,recipient.data) &&
                QuoteRealm(lender,borrower,op,amount,out var current) && current==terms,
                () => Realm(lender,borrower,op,amount));
            return new RealmOffer(recipient,label,once);
        }

        internal static bool HasRealmPolicy()
        {
            if (!politySearched)
            {
                politySearched=true;
                polity=Bind<Func<Kingdom,bool>>("LAPIS0X0_DIPLOMACY_OVERHAUL","DiplomacyOverhaul.Policies",
                    "EffectiveCivicRealmLending",typeof(Kingdom));
            }
            return polity!=null;
        }
        private static bool Eligible(Kingdom k)
        {
            try { return polity!=null && polity(k); }
            catch { polity=null; return false; }
        }

        private static bool RealmCurrent(Kingdom k) => k != null && k.data != null && k.isAlive() && k.isCiv() &&
            k.getID() > 0 && ReferenceEquals(World.world.kingdoms.get(k.getID()),k);
        internal static bool ActorCurrent(Actor a) => a != null && a.data != null && a.isAlive() && a.isKingdomCiv() &&
            a.getID() > 0 && ReferenceEquals(World.world.units.get(a.getID()),a);
        private static bool ValidAmount(int amount) => amount > 0 && amount <= BankBook.Limit;
        private static string Read(Kingdom k) { k.data.get(Key,out string s,null); return s; }
        private static BankEndpoint Book(Kingdom k,BankBook a,BankBook b) =>
            BankEndpoint.State(() => Read(k),s => k.data.set(Key,s),a,b);

        private static VerifiedWalletTransfer.Status Guarded(Func<VerifiedWalletTransfer.Status> prepare)
        {
            try { return prepare(); }
            catch (FormatException) { return VerifiedWalletTransfer.Status.Invalid; }
        }

        private static VerifiedWalletTransfer.Status Execute(int amount,Func<bool> owns,BankEndpoint a,BankEndpoint b)
        {
            CashSettlementAuthority.Paying=true;
            try
            {
                var result=BankSettlement.Move(CashSettlementAuthority.Ledger,amount,owns,a,b);
                if (result == VerifiedWalletTransfer.Status.Hold) CashSettlementAuthority.Hold(null);
                return result;
            }
            catch (Exception error)
            {
                CashSettlementAuthority.Hold(error);
                return VerifiedWalletTransfer.Status.Hold;
            }
            finally { CashSettlementAuthority.Paying=false; }
        }

        private static bool Known(Kingdom a, Kingdom b)
        {
            if (!searched)
            {
                searched=true;
                knows=Bind<Func<Kingdom,Kingdom,bool>>(FirstContactUid,"DivineDynasties.FirstContact.Main","Knows",
                    typeof(Kingdom),typeof(Kingdom));
            }
            if (knows == null) return false;
            try { return knows(a,b) && knows(b,a); }
            catch { knows=null; return false; }
        }

        private static T Bind<T>(string uid,string typeName,string methodName,params Type[] args) where T:Delegate
        {
            try
            {
                IMod found=null;
                ModDeclare declaration=null;
                foreach (var mod in WorldBoxMod.LoadedMods)
                {
                    var d=mod?.GetDeclaration();
                    if (d?.UID != uid) continue;
                    if (found != null) return null;
                    found=mod; declaration=d;
                }
                if (found == null || !WorldBoxMod.TryGetLoadedMod(declaration,out var active) ||
                    !ReferenceEquals(active,found)) return null;
                var type=found.GetType().Assembly.GetType(typeName,false,false);
                var method=type?.GetMethod(methodName,BindingFlags.Public|BindingFlags.Static|BindingFlags.DeclaredOnly,
                    null,args,null);
                return method==null || method.ReturnType!=typeof(bool) || method.ContainsGenericParameters ?
                    null : (T)Delegate.CreateDelegate(typeof(T),method,false);
            }
            catch { return null; }
        }
    }
}

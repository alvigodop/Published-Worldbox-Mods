using System;
using System.Collections.Generic;
using System.Threading;
using ai.behaviours;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    public sealed class CivicPayrollMod : BasicMod<CivicPayrollMod>
    {
        internal const string Owner = "driftai.worldbox.civic-payroll";
        public static bool HasParliamentWageScheduleConsumer() =>
            ParliamentaryPayroll.Mode == ExtractionWageMode.Parliament;

        public static bool HasParliamentMunicipalConsumer() => ParliamentaryPayroll.Mode == ExtractionWageMode.Parliament;
        public static bool HasParliamentTreasuryConsumer() => ParliamentaryPayroll.Mode == ExtractionWageMode.Parliament;

        private static bool banking;
        public static bool HasCivicBanking() => banking;

        protected override void OnModLoad()
        {
            // The loader derives its switch label and hover text from these two locale keys.
            RegisterPayrollLabel("ParliamentaryExtractionWage", "Parliamentary Payroll");
            RegisterPayrollLabel("ParliamentaryExtractionWage Description",
                "Replaces legacy automatic payroll. On by default, but wages stay off in each kingdom until its Parliament adopts a Civic Payroll policy and the chosen payer has available funds. Setting changes take effect after restarting WorldBox.");
            RegisterPayrollLabel("EnableCivicBanking", "Civic Banking (Alt+B)");
            RegisterPayrollLabel("EnableCivicBanking Description",
                "Select a citizen and open Civic Banking with Alt+B while paused. Optional; restart after changing the switch.");
            RegisterPayrollLabel("dd_civic_bank_title", "Civic Banking");
            RegisterPayrollLabel("RoyalTreasuryFirstMusterPay","Royal Treasury first muster stipend");
            RegisterPayrollLabel("RoyalTreasuryFirstMusterPay Description","Optional one-time native muster stipend only where Parliament has approved Royal Treasury Civic Payroll. Restarts apply this switch.");
            RegisterPayrollLabel("CivicMarketAndLivingStandards", "Civic Market & Living Standards");
            RegisterPayrollLabel("CivicMarketAndLivingStandards Description", "Demand-sensitive food & personal equipment markets, conserved municipal revenue, civic food relief, corruption safeguards, and economic happiness/loyalty.");
            RegisterPayrollLabel("CareerSeniorityWages", "Career Seniority Wages");
            RegisterPayrollLabel("CareerSeniorityWages Description", "Awards +1 career pay for veteran (level 5+) skilled workers under adopted profession wage schedules.");
            RegisterPayrollLabel("ExtendedFamilyInheritance", "Spouse & Kin Estate Fallback");
            RegisterPayrollLabel("ExtendedFamilyInheritance Description", "When a dying elder has no eligible living direct children, passes cash estate to living spouse or same-family adult kin.");
            var config = GetConfig();
            bool parliamentaryMuster=Enabled(config,"RoyalTreasuryFirstMusterPay");
            var mode = ExtractionWagePolicy.Select(false, Enabled(config, "ParliamentaryExtractionWage"));
            bool estates = Enabled(config, "DirectChildCashInheritance");
            ConstructionCompletionWages=Enabled(config,"ConstructionCompletionWages");
            CareerSeniorityWages = Enabled(config, "CareerSeniorityWages");
            ExtendedFamilyInheritance = Enabled(config, "ExtendedFamilyInheritance");
            bool civicMarket = Enabled(config, "CivicMarketAndLivingStandards");
            banking = Enabled(config,"EnableCivicBanking");
            if (mode == ExtractionWageMode.Off && !estates && !banking && !civicMarket)
            {
                LogInfo("[CivicPayroll] Disabled; no native patches applied.");
                return;
            }
            CashSettlementAuthority.MainThread = Thread.CurrentThread.ManagedThreadId;
            if (banking)
                GetGameObject().AddComponent<CivicBankKey>();
            var harmony = new Harmony(Owner);
            if (civicMarket)
            {
                CivicMarketHooks.Install(harmony);
                LogInfo("[CivicPayroll] Enabled: demand-sensitive civic market, personal equipment purchases, relief subsidies, and living-standard loyalty/happiness.");
            }
            if (mode == ExtractionWageMode.Off && !estates) return;
            if (mode != ExtractionWageMode.Off)
            {
                ParliamentaryPayroll.Mode = mode;
                harmony.CreateClassProcessor(typeof(PayrollHook)).Patch();
                if (parliamentaryMuster)
                    harmony.CreateClassProcessor(typeof(CivicMusterPay)).Patch();
                if (ConstructionCompletionWages)
                    harmony.CreateClassProcessor(typeof(PayrollHook.ConstructedWork)).Patch();
                LogInfo("[CivicPayroll] Parliamentary mode: only adopted extraction payroll ordinances can pay.");
            }
            if (estates)
            {
                harmony.CreateClassProcessor(typeof(CashInheritanceHook)).Patch();
                LogInfo("[CivicPayroll] Enabled: native old-age cash inheritance for eligible direct children.");
            }
        }

        private static void RegisterPayrollLabel(string key, string value)
        {
            NeoModLoader.General.LM.Add("en", key, value);
            if (LocalizedTextManager.instance != null)
                NeoModLoader.General.LM.AddToCurrentLocale(key, value);
        }

        internal static bool ConstructionCompletionWages { get; private set; }
        internal static bool CareerSeniorityWages { get; private set; }
        internal static bool ExtendedFamilyInheritance { get; private set; }

        private static bool Enabled(ModConfig config, string key)
        {
            try
            {
                var group = config?["Civic Payroll"];
                return group != null && group.TryGetValue(key, out ModConfigItem item) && item.BoolVal;
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(BehExtractResourcesFromBuilding), "execute", new[] { typeof(Actor) })]
    internal static partial class PayrollHook
    {
        private const int MaxOutputs = 16;
        private static int witnessed;

        private sealed class JobWitness
        {
            internal Actor Worker, Sponsor;
            internal ActorData WorkerData, SponsorData;
            internal KingdomData TreasuryData;
            internal City City;
            internal Kingdom Kingdom;
            internal Building Source, GoldStorage;
            internal CityData MunicipalCityData;
            internal CityResources MunicipalResources;
            internal long MunicipalCityId, MunicipalStorageId;
            internal CitizenJobAsset Job;
            internal int Wage, Schedule;
            internal bool Shared;
            internal MapStats World;
            internal long WorkerId, SponsorId, TreasuryRealmId;
            internal ExtractionWageSponsor SponsorKind;
            internal readonly Dictionary<string, int> Before = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(Actor __0, out JobWitness __state) => Witness(__0, false, out __state);

        private static void Witness(Actor __0, bool construction, out JobWitness __state)
        {
            __state = null;
            if (CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady())
                return;
            try
            {
                var worker = __0;
                var city = worker?.city;
                var kingdom = city?.kingdom;
                var source = worker?.beh_building_target;
                if (city == null || kingdom == null || !city.isAlive() || !kingdom.isAlive() ||
                    !EligibleActor(worker, city, kingdom) || worker.money >= VerifiedWalletTransfer.NativeCashCap ||
                    worker.citizen_job == null || source == null)
                    return;

                var kind = ParliamentaryPayroll.EffectiveSponsor(kingdom);
                bool royal = kind == ExtractionWageSponsor.RoyalTreasury;
                bool municipal = kind == ExtractionWageSponsor.MunicipalGold;
                int schedule = ParliamentaryPayroll.EffectiveSchedule(kingdom);
                int wage = CivicPayrollMod.CareerSeniorityWages
                    ? CompensationQuote.CareerRate(schedule != 0, worker.citizen_job.id, worker.level, true)
                    : CompensationQuote.Rate(schedule != 0, worker.citizen_job.id);
                bool shared = schedule == 2 && wage >= 2 && (royal || municipal);
                var sponsor = royal || municipal ? null : CurrentSponsor(kind, city, kingdom);
                var vault = municipal || shared ? MunicipalGoldStorage(city,shared ? wage/2 : wage) : null;
                if ((royal || shared) && (!ParliamentaryPayroll.TreasuryBound || kingdom.data == null) ||
                    (municipal || shared) && (vault == null || city.data == null) ||
                    !royal && !municipal && (sponsor == null || ReferenceEquals(worker,sponsor) || sponsor.money<wage) ||
                    (schedule != 0 && worker.money > VerifiedWalletTransfer.NativeCashCap-wage))
                    return;
                if (construction && (worker.citizen_job.id!="builder" || !source.isUnderConstruction() ||
                    source.getCity()!=city || !ReferenceEquals(World.world.buildings?.get(source.getID()),source)))
                    return;
                var outputs = source.asset?.resources_given;
                if (!construction && (outputs == null || outputs.Count == 0 || outputs.Count > MaxOutputs))
                    return;
                var job = new JobWitness {
                    World = World.world.map_stats, City = city, Kingdom = kingdom, Source = source,
                    Job = worker.citizen_job, Worker = worker, Sponsor = sponsor, SponsorKind = kind,
                    WorkerData = worker.data, SponsorData = sponsor?.data, WorkerId = worker.getID(), SponsorId = sponsor?.getID() ?? 0,
                    TreasuryData = royal || shared ? kingdom.data : null, TreasuryRealmId = royal || shared ? kingdom.getID() : 0,
                    GoldStorage = vault, MunicipalCityData = municipal || shared ? city.data : null,
                    MunicipalResources = vault?.resources, MunicipalCityId = municipal || shared ? city.getID() : 0,
                    Wage=wage, Schedule=schedule, Shared=shared,
                    MunicipalStorageId = vault?.getID() ?? 0
                };
                if (job.WorkerId<=0 || (municipal || shared) &&
                    (job.MunicipalCityId<=0 || job.MunicipalStorageId<=0 || job.MunicipalResources==null) ||
                    (royal || shared) && job.TreasuryRealmId<=0 ||
                    !royal && !municipal && (job.SponsorId<=0 || job.WorkerId==job.SponsorId))
                    return;
                if(construction) { __state=job; return; }
                var bag = Resources(worker);
                foreach (var output in outputs)
                    if (output.amount > 0 && !string.IsNullOrEmpty(output.id))
                        job.Before[output.id] = Amount(bag, output.id);
                if (job.Before.Count > 0)
                    __state = job;
            }
            catch (Exception error) { CashSettlementAuthority.Hold(error); }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Actor __0, BehResult __result, bool __runOriginal, ref JobWitness __state)
        {
            var job = __state;
            __state = null;
            if (!__runOriginal || __result != BehResult.Continue || job == null || CashSettlementAuthority.Blocked ||
                !ReferenceEquals(__0, job.Worker))
                return;
            try
            {
                if (!Owns(job))
                    return;
                var bag = Resources(job.Worker);
                string product = null;
                int increase = 0;
                foreach (var output in job.Before)
                {
                    increase = Amount(bag, output.Key) - output.Value;
                    if (increase > 0) { product = output.Key; break; }
                }
                PayWitnessedWork(job,product,increase);
            }
            catch (Exception error) { CashSettlementAuthority.Hold(error); }
        }

        private static void PayWitnessedWork(JobWitness job,string product,int increase)
        {
                // Admit the currently applicable ordinance before starting an
                // irreversible native transfer. During settlement the ledger
                // owns reconciliation, not a second political decision.
                if (product == null || ParliamentaryPayroll.EffectiveSponsor(job.Kingdom) != job.SponsorKind ||
                    ParliamentaryPayroll.EffectiveSchedule(job.Kingdom) != job.Schedule)
                    return;
                if (job.Shared) { SharedPayment(job,product); return; }

                bool royal = job.SponsorKind == ExtractionWageSponsor.RoyalTreasury;
                bool municipal = job.SponsorKind == ExtractionWageSponsor.MunicipalGold;
                int reserve = royal ? ParliamentaryPayroll.TreasuryReserve(job.Kingdom) :
                    municipal ? ParliamentaryPayroll.MunicipalReserve(job.City) : 0;
                if (municipal && (job.City.getResourcesAmount("gold") <= reserve || job.GoldStorage.getResourcesAmount("gold") < job.Wage))
                    return;
                Func<int> donor = municipal ? (Func<int>)(() => job.City.getResourcesAmount("gold")) :
                    royal ? (Func<int>)(() => ParliamentaryPayroll.TreasuryBalance(job.Kingdom)) : () => job.Sponsor.money;
                Action<int> adjust = municipal ? (Action<int>)(n => AdjustMunicipalGold(job.GoldStorage,n)) :
                    royal ? (Action<int>)(amount => ParliamentaryPayroll.TreasuryAdjust(job.Kingdom,amount)) : job.Sponsor.addMoney;
                int payerBefore = donor(), workerBefore = job.Worker.money;
                if (job.Schedule != 0 && (payerBefore < reserve || payerBefore-reserve<job.Wage ||
                    workerBefore>VerifiedWalletTransfer.NativeCashCap-job.Wage)) return;
                CashSettlementAuthority.Paying = true;
                try
                {
                    var state = CashSettlementAuthority.Ledger.Move(job.Wage, () => Owns(job), donor, () => job.Worker.money,
                        adjust, job.Worker.addMoney, royal || municipal ? int.MaxValue : VerifiedWalletTransfer.NativeCashCap, reserve);
                    if (state == VerifiedWalletTransfer.Status.Hold)
                    {
                        CashSettlementAuthority.Hold(null);
                        return;
                    }
                    if (state == VerifiedWalletTransfer.Status.Transferred)
                    {
                        CivicMarketHooks.RecordWageEarned(job.Worker, job.Wage);
                        if (++witnessed <= 24)
                            Debug.Log("[CivicPayroll] settled city=" + job.City.getID() +
                                " sponsor=" + job.SponsorId + " worker=" + job.WorkerId + " funding=" + job.SponsorKind +
                                (royal ? " treasury_realm=" + job.TreasuryRealmId + " protected_reserve=" + reserve + " treasury_units=" : municipal ? " city_gold=" : " sponsor_cash=") +
                                payerBefore + "->" + donor() +
                                " worker_cash=" + workerBefore + "->" + job.Worker.money +
                                " product=" + product + " units=" + increase);
                    }
                }
                finally { CashSettlementAuthority.Paying = false; }
        }

        // Only a genuine native completion from the city builder can pay cash.
        // Native build loot is independent and remains untouched.
        [HarmonyPatch(typeof(BehBuildTarget),nameof(BehBuildTarget.execute),new[]{typeof(Actor)})]
        internal static class ConstructedWork
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(Actor __0,out JobWitness __state)
            {
                __state=null;
                if (CivicPayrollMod.ConstructionCompletionWages)
                    Witness(__0,true,out __state);
            }

            [HarmonyPriority(Priority.Last)]
            static void Postfix(Actor __0,BehResult __result,bool __runOriginal,ref JobWitness __state)
            {
                var job=__state;
                __state=null;
                if (job==null || !__runOriginal || __result!=BehResult.Continue ||
                    CashSettlementAuthority.Blocked || !ReferenceEquals(job.Worker,__0)) return;
                try
                {
                    if (job.Source.isUnderConstruction() || !job.Source.isUsable() ||
                        job.Source.getCity()!=job.City ||
                        !ReferenceEquals(World.world.buildings?.get(job.Source.getID()),job.Source) ||
                        !Owns(job)) return;
                    PayWitnessedWork(job,"construction-complete",1);
                }
                catch(Exception error){CashSettlementAuthority.Hold(error);}
            }
        }

        private static bool EligibleActor(Actor actor, City city, Kingdom kingdom) => actor != null && actor.data != null &&
            actor.isAlive() && actor.isKingdomCiv() && ReferenceEquals(actor.city, city) &&
            ReferenceEquals(actor.kingdom, kingdom);

        private static Actor CurrentSponsor(ExtractionWageSponsor kind, City city, Kingdom kingdom)
        {
            if (kind == ExtractionWageSponsor.LocalLeader)
            {
                var leader = city.leader;
                return EligibleActor(leader, city, kingdom) ? leader : null;
            }
            if (kind == ExtractionWageSponsor.KingPersonalCash)
            {
                var king = kingdom.king;
                // A king may reside in another city. Native actor and kingdom identity
                // must agree; neither a proxy ruler nor a different wallet can pay.
                return king != null && king.data != null && king.isAlive() && king.isKingdomCiv() &&
                    king.isKing() && ReferenceEquals(king.kingdom, kingdom) && king.getID() > 0 &&
                    ReferenceEquals(World.world.units.get(king.getID()), king) ? king : null;
            }
            return null;
        }

        private static Building MunicipalGoldStorage(City city,int wage)
        {
            if (ParliamentaryPayroll.MunicipalReserve == null || city.storages == null ||
                city.storages.Count > 32 || city.getResourcesAmount("gold") <= ParliamentaryPayroll.MunicipalReserve(city))
                return null;
            foreach (var slot in city.storages)
                if (slot != null && slot.isUsable() && slot.getResourcesAmount("gold") >= wage)
                    return slot;
            return null;
        }

        internal static void AdjustMunicipalGold(Building storage, int amount)
        {
            // The same native stockpile and gold slot used by City.takeResource.
            // Refund the original slot only, never a randomly selected building.
            if (amount < 0) storage.takeResource("gold", -amount);
            else if (amount > 0) storage.addResources("gold", amount);
        }

        private static bool OwnsMunicipal(JobWitness job) => ParliamentaryPayroll.MunicipalReserve != null &&
            !job.City.isGettingCaptured() && job.City.getID() == job.MunicipalCityId &&
            ReferenceEquals(World.world.cities?.get(job.MunicipalCityId),job.City) &&
            ReferenceEquals(job.City.data,job.MunicipalCityData) && job.City.storages != null && job.City.storages.Count <= 32 &&
            job.GoldStorage != null && job.GoldStorage.isUsable() && job.GoldStorage.getID() == job.MunicipalStorageId &&
            job.City.storages.Contains(job.GoldStorage) && ReferenceEquals(job.GoldStorage.resources,job.MunicipalResources);

        private static bool Owns(JobWitness job) => CashSettlementAuthority.WorldReady() && ReferenceEquals(World.world.map_stats, job.World) &&
            job.City.isAlive() && job.Kingdom.isAlive() && ReferenceEquals(job.City.kingdom, job.Kingdom) &&
            (job.Shared ? OwnsMunicipal(job) && OwnsTreasury(job) :
             job.SponsorKind == ExtractionWageSponsor.MunicipalGold ? OwnsMunicipal(job) :
             job.SponsorKind == ExtractionWageSponsor.RoyalTreasury ?
                OwnsTreasury(job) :
                job.Sponsor != null && ReferenceEquals(CurrentSponsor(job.SponsorKind,job.City,job.Kingdom),job.Sponsor) &&
                ReferenceEquals(job.Sponsor.data,job.SponsorData) && job.Sponsor.getID() == job.SponsorId) &&
            EligibleActor(job.Worker, job.City, job.Kingdom) &&
            ReferenceEquals(job.Worker.data, job.WorkerData) && job.Worker.getID() == job.WorkerId &&
            ReferenceEquals(job.Worker.citizen_job, job.Job) && ReferenceEquals(job.Worker.beh_building_target, job.Source);

        private static bool OwnsTreasury(JobWitness job) => ParliamentaryPayroll.TreasuryBound && job.TreasuryRealmId > 0 &&
            job.Kingdom.getID() == job.TreasuryRealmId && ReferenceEquals(World.world.kingdoms?.get(job.TreasuryRealmId),job.Kingdom) &&
            ReferenceEquals(job.Kingdom.data,job.TreasuryData);

        private static void SharedPayment(JobWitness job,string product)
        {
            int cityBefore=job.City.getResourcesAmount("gold"), slotBefore=job.GoldStorage.getResourcesAmount("gold");
            int crownBefore=ParliamentaryPayroll.TreasuryBalance(job.Kingdom);
            if (!CompensationQuote.TryShares(job.Wage,cityBefore,ParliamentaryPayroll.MunicipalReserve(job.City),
                slotBefore,crownBefore,ParliamentaryPayroll.TreasuryReserve(job.Kingdom),job.Worker.money,
                out int cityShare,out int crownShare)) return;
            int CityBalance()
            {
                int city=job.City.getResourcesAmount("gold"), slot=job.GoldStorage.getResourcesAmount("gold");
                if ((long)cityBefore-city != (long)slotBefore-slot)
                    throw new InvalidOperationException("Borrowed payroll stockpile ownership changed.");
                return city;
            }
            var owner = new SharedCompensationDonor(cityShare,crownShare,()=>Owns(job),CityBalance,
                ()=>ParliamentaryPayroll.TreasuryBalance(job.Kingdom),
                n=>AdjustMunicipalGold(job.GoldStorage,n),n=>ParliamentaryPayroll.TreasuryAdjust(job.Kingdom,n));
            CashSettlementAuthority.Paying=true;
            try
            {
                var outcome=CashSettlementAuthority.Ledger.Move(job.Wage,()=>Owns(job),owner.Balance,()=>job.Worker.money,
                    owner.Adjust,job.Worker.addMoney,job.Wage);
                if (outcome==VerifiedWalletTransfer.Status.Hold) CashSettlementAuthority.Hold(null);
                else if (outcome==VerifiedWalletTransfer.Status.Transferred)
                {
                    CivicMarketHooks.RecordWageEarned(job.Worker, job.Wage);
                    if (++witnessed<=24)
                        Debug.Log("[CivicPayroll] settled shared city="+job.City.getID()+" worker="+job.WorkerId+
                            " city_gold="+cityShare+" treasury_gold="+crownShare+" profession="+job.Job.id+" product="+product);
                }
            }
            finally { CashSettlementAuthority.Paying=false; }
        }

        private static Dictionary<string, ResourceContainer> Resources(Actor actor) => actor.inventory == null
            ? null : ActorBagExtensions.getResources(actor.inventory);

        private static int Amount(Dictionary<string, ResourceContainer> bag, string id) =>
            bag != null && bag.TryGetValue(id, out var item) ? item.amount : 0;

    }
}

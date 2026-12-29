using System;
using System.Collections.Generic;
using System.Reflection;
using ai.behaviours;
using HarmonyLib;
using NeoModLoader;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    public static class CivicMarketObservation
    {
        public static bool TryReadCityStanding(
            City city, out int foodPrice, out int loyaltyDelta,
            out int purchases, out int reliefEvents, out int skimEvents)
        {
            foodPrice = loyaltyDelta = purchases = reliefEvents = skimEvents = 0;
            if (city == null || !CivicMarketHooks.Enabled || !CashSettlementAuthority.WorldReady())
                return false;
            return CivicMarketHooks.TrySnapshotCity(city, out foodPrice, out loyaltyDelta,
                out purchases, out reliefEvents, out skimEvents);
        }

        public static bool TryReadActorFinance(
            Actor actor, out int wagesEarned, out int purchasesMade, out int reliefReceived)
        {
            wagesEarned = purchasesMade = reliefReceived = 0;
            if (actor == null || !CashSettlementAuthority.WorldReady())
                return false;
            return CivicMarketHooks.TrySnapshotActor(actor.getID(), out wagesEarned, out purchasesMade, out reliefReceived);
        }
    }

    internal static class CivicMarketHooks
    {
        internal const string Owner = "driftai.worldbox.civic-payroll.market";
        private const string TradeBoxUid = "LOUS12_TRADEBOX";
        private const string DiplomacyUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private const string HappyPurchase = "dd_market_purchase";
        private const string HappyHardship = "dd_economic_hardship";
        private const string HappyRelief = "dd_civic_relief";
        private const string HappyProsperity = "dd_wage_prosperity";
        private const string LoyaltyEconomic = "dd_economic_standing";
        private const int MaxTrackedCities = 512;
        private const int MaxTrackedActors = 4096;

        internal static bool Enabled { get; private set; }
        private static bool hooksInstalled;
        private static MapStats lastWorld;

        private sealed class CityLedger
        {
            internal int Purchases;
            internal int ReliefEvents;
            internal int SkimEvents;
            internal int LastLoyaltyDelta;
            internal double LastLoyaltyTime = -999;
        }

        private sealed class ActorLedger
        {
            internal int WagesEarned;
            internal int PurchasesMade;
            internal int ReliefReceived;
        }

        private static readonly Dictionary<long, CityLedger> cityLedgers = new Dictionary<long, CityLedger>();
        private static readonly Dictionary<long, ActorLedger> actorLedgers = new Dictionary<long, ActorLedger>();

        private static bool bridgesBound;
        private static MethodInfo tradeTryGet;
        private static PropertyInfo tradeProsperityProp;
        private static Func<Kingdom, int> foodReliefPolicy;
        private static Func<Item, bool> isOfficialArms, isLocalArms;

        internal static void Install(Harmony harmony)
        {
            if (hooksInstalled) return;
            hooksInstalled = true;
            Enabled = true;
            RegisterNativeAssets();
            harmony.CreateClassProcessor(typeof(FoodMarketPatch)).Patch();
            harmony.CreateClassProcessor(typeof(PersonalEquipmentPatch)).Patch();
            harmony.CreateClassProcessor(typeof(RepairRevenuePatch)).Patch();
        }

        private static void RegisterNativeAssets()
        {
            RegisterLocale("dd_market_purchase", "Bought better equipment");
            RegisterLocale("dd_economic_hardship", "Could not afford food");
            RegisterLocale("dd_civic_relief", "Received civic food relief");
            RegisterLocale("dd_wage_prosperity", "Thriving from paid work");
            RegisterLocale("dd_loyalty_economic_pos", "Economic prosperity");
            RegisterLocale("dd_loyalty_economic_neg", "Economic hardship");

            var happy = AssetManager.happiness_library;
            if (happy != null)
            {
                AddHappiness(happy, HappyPurchase, 8, "ui/Icons/iconGold");
                AddHappiness(happy, HappyHardship, -10, "ui/Icons/iconGold");
                AddHappiness(happy, HappyRelief, 5, "ui/Icons/iconResBread");
                AddHappiness(happy, HappyProsperity, 6, "ui/Icons/iconGold");
            }

            var loyalty = AssetManager.loyalty_library;
            if (loyalty != null && !loyalty.has(LoyaltyEconomic))
            {
                loyalty.add(new LoyaltyAsset
                {
                    id = LoyaltyEconomic,
                    translation_key = "dd_loyalty_economic_pos",
                    translation_key_negative = "dd_loyalty_economic_neg",
                    calc = CalculateCityLoyalty
                });
            }
        }

        private static void AddHappiness(HappinessLibrary library, string id, int value, string icon)
        {
            if (library.has(id)) return;
            library.add(new HappinessAsset
            {
                id = id,
                value = value,
                path_icon = icon,
                show_change_happiness_effect = true,
                ignored_by_psychopaths = false
            });
        }

        private static void RegisterLocale(string key, string value)
        {
            NeoModLoader.General.LM.Add("en", key, value);
            if (LocalizedTextManager.instance != null)
                NeoModLoader.General.LM.AddToCurrentLocale(key, value);
        }

        private static void EnsureEpoch()
        {
            var current = World.world?.map_stats;
            if (!ReferenceEquals(current, lastWorld))
            {
                lastWorld = current;
                cityLedgers.Clear();
                actorLedgers.Clear();
            }
        }

        private static CityLedger LedgerFor(City city)
        {
            EnsureEpoch();
            long id = city.getID();
            if (!cityLedgers.TryGetValue(id, out var ledger))
            {
                if (cityLedgers.Count >= MaxTrackedCities) cityLedgers.Clear();
                ledger = new CityLedger();
                cityLedgers[id] = ledger;
            }
            return ledger;
        }

        private static ActorLedger LedgerForActor(long actorId)
        {
            EnsureEpoch();
            if (actorId <= 0) return null;
            if (!actorLedgers.TryGetValue(actorId, out var ledger))
            {
                if (actorLedgers.Count >= MaxTrackedActors) actorLedgers.Clear();
                ledger = new ActorLedger();
                actorLedgers[actorId] = ledger;
            }
            return ledger;
        }

        internal static void RecordWageEarned(Actor worker, int amount)
        {
            if (!Enabled || worker == null || amount <= 0) return;
            var ledger = LedgerForActor(worker.getID());
            if (ledger != null) ledger.WagesEarned += amount;
            if (worker.money >= 10 && !worker.hasHappinessEntry(HappyProsperity, 45f))
                worker.changeHappiness(HappyProsperity, 0);
        }

        internal static bool TrySnapshotCity(
            City city, out int foodPrice, out int loyaltyDelta,
            out int purchases, out int reliefEvents, out int skimEvents)
        {
            EnsureEpoch();
            foodPrice = MarketPricing.FoodPrice(1, city.countFoodTotal(), city.getPopulationPeople(),
                ReadTradeProsperity(city), StanceOf(city));
            loyaltyDelta = CalculateCityLoyalty(city);
            if (cityLedgers.TryGetValue(city.getID(), out var ledger))
            {
                purchases = ledger.Purchases;
                reliefEvents = ledger.ReliefEvents;
                skimEvents = ledger.SkimEvents;
            }
            else
            {
                purchases = reliefEvents = skimEvents = 0;
            }
            return true;
        }

        internal static bool TrySnapshotActor(long actorId, out int wages, out int purchases, out int relief)
        {
            EnsureEpoch();
            if (actorLedgers.TryGetValue(actorId, out var ledger))
            {
                wages = ledger.WagesEarned;
                purchases = ledger.PurchasesMade;
                relief = ledger.ReliefReceived;
                return true;
            }
            wages = purchases = relief = 0;
            return false;
        }

        private static void BindOptionalBridges()
        {
            if (bridgesBound) return;
            bridgesBound = true;
            try
            {
                foreach (var mod in WorldBoxMod.LoadedMods)
                {
                    var decl = mod?.GetDeclaration();
                    if (decl == null) continue;
                    var asm = mod.GetType().Assembly;
                    if (string.Equals(decl.UID, TradeBoxUid, StringComparison.OrdinalIgnoreCase))
                    {
                        var api = asm.GetType("Lous12.TradeBox.API.TradeBoxAPI", false, false);
                        var econType = asm.GetType("Lous12.TradeBox.Economy.CityEconomy", false, false);
                        if (api != null && econType != null)
                        {
                            tradeTryGet = api.GetMethod("TryGetCityEconomy",
                                BindingFlags.Public | BindingFlags.Static);
                            tradeProsperityProp = econType.GetProperty("Prosperity",
                                BindingFlags.Public | BindingFlags.Instance);
                        }
                    }
                    else if (string.Equals(decl.UID, DiplomacyUid, StringComparison.OrdinalIgnoreCase))
                    {
                        var pol = asm.GetType("DiplomacyOverhaul.Policies", false, false);
                        var reliefMethod = pol?.GetMethod("EffectiveCivicFoodRelief",
                            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                        if (reliefMethod?.ReturnType == typeof(int))
                            foodReliefPolicy = (Func<Kingdom, int>)Delegate.CreateDelegate(
                                typeof(Func<Kingdom, int>), reliefMethod, false);

                        var armory = asm.GetType("DiplomacyOverhaul.Armory", false, false);
                        var off = armory?.GetMethod("IsOfficial", BindingFlags.Public | BindingFlags.Static,
                            null, new[] { typeof(Item) }, null);
                        var loc = armory?.GetMethod("IsLocal", BindingFlags.Public | BindingFlags.Static,
                            null, new[] { typeof(Item) }, null);
                        if (off?.ReturnType == typeof(bool))
                            isOfficialArms = (Func<Item, bool>)Delegate.CreateDelegate(typeof(Func<Item, bool>), off, false);
                        if (loc?.ReturnType == typeof(bool))
                            isLocalArms = (Func<Item, bool>)Delegate.CreateDelegate(typeof(Func<Item, bool>), loc, false);
                    }
                }
            }
            catch (Exception) { }
        }

        private static float ReadTradeProsperity(City city)
        {
            BindOptionalBridges();
            if (tradeTryGet == null || tradeProsperityProp == null || city == null) return -1f;
            try
            {
                var args = new object[] { city.getID().ToString(), null };
                if (tradeTryGet.Invoke(null, args) is bool ok && ok && args[1] != null)
                {
                    object val = tradeProsperityProp.GetValue(args[1], null);
                    if (val is float f && !float.IsNaN(f) && !float.IsInfinity(f))
                        return f;
                }
            }
            catch (Exception) { }
            return -1f;
        }

        private static bool HasFoodReliefPolicy(Kingdom kingdom)
        {
            BindOptionalBridges();
            if (foodReliefPolicy == null || kingdom == null || !kingdom.isAlive()) return false;
            try { return foodReliefPolicy(kingdom) > 0; }
            catch (Exception) { return false; }
        }

        private static bool IsProtectedMilitaryArms(Item item)
        {
            BindOptionalBridges();
            if (item == null) return false;
            try
            {
                if (isOfficialArms != null && isOfficialArms(item)) return true;
                if (isLocalArms != null && isLocalArms(item)) return true;
            }
            catch (Exception) { }
            return false;
        }

        internal static RulerEconomicStance StanceOf(Actor ruler)
        {
            if (ruler == null || !ruler.isAlive()) return RulerEconomicStance.Balanced;
            return MarketPricing.ClassifyRulerStance(
                ruler.hasTrait("greedy"),
                ruler.hasTrait("evil"),
                ruler.hasTrait("psychopath"),
                ruler.hasTrait("honest"),
                ruler.hasTrait("peaceful") || ruler.hasTrait("pacifist"),
                ruler.hasTrait("content"),
                ruler.hasTrait("ambitious"));
        }

        internal static RulerEconomicStance StanceOf(City city)
        {
            if (city == null) return RulerEconomicStance.Balanced;
            if (city.leader != null && city.leader.isAlive()) return StanceOf(city.leader);
            if (city.kingdom?.king != null && city.kingdom.king.isAlive()) return StanceOf(city.kingdom.king);
            return RulerEconomicStance.Balanced;
        }

        private static void DepositMarketRevenue(City city, int revenue)
        {
            if (city == null || !city.isAlive() || revenue <= 0) return;
            var kingdom = city.kingdom;
            var leader = city.leader;
            var king = kingdom?.king;
            var leaderStance = StanceOf(leader);
            bool oversight = kingdom != null &&
                ParliamentaryPayroll.EffectiveSponsor(kingdom) != ExtractionWageSponsor.None;
            bool honestKing = king != null && king.isAlive() && king.hasTrait("honest");
            int leaderCash = leader != null && leader.isAlive() ? leader.money : -1;

            int skim = MarketPricing.CorruptionSkim(revenue, leaderStance, oversight, honestKing, leaderCash);
            if (skim > 0 && leader != null && leader.isAlive() && ReferenceEquals(leader.city, city))
            {
                leader.addMoney(skim);
                LedgerFor(city).SkimEvents++;
                revenue -= skim;
            }
            if (revenue > 0 && city.hasStorages())
                city.addResourcesToRandomStockpile("gold", revenue);
        }

        private static int CalculateCityLoyalty(City city)
        {
            if (!Enabled || !CashSettlementAuthority.WorldReady() || city == null || !city.isAlive())
                return 0;
            var ledger = LedgerFor(city);
            double now = World.world.getCurWorldTime();
            if (now - ledger.LastLoyaltyTime < 4.0 && now >= ledger.LastLoyaltyTime)
                return ledger.LastLoyaltyDelta;

            int pop = city.getPopulationPeople();
            int food = city.countFoodTotal();
            int sampled = 0, destitute = 0, affluent = 0;
            var units = city.units;
            if (units != null && units.Count > 0)
            {
                int step = Math.Max(1, units.Count / 24);
                for (int i = 0; i < units.Count && sampled < 24; i += step)
                {
                    var u = units[i];
                    if (u == null || !u.isAlive() || !u.isAdult()) continue;
                    sampled++;
                    if (u.money <= 0) destitute++;
                    else if (u.money >= 8) affluent++;
                }
            }

            var kingdom = city.kingdom;
            bool payroll = kingdom != null &&
                ParliamentaryPayroll.EffectiveSponsor(kingdom) != ExtractionWageSponsor.None;
            bool relief = HasFoodReliefPolicy(kingdom) || StanceOf(city) == RulerEconomicStance.Generous;

            int delta = MarketPricing.CityEconomicLoyaltyDelta(
                food, pop, sampled, destitute, affluent, payroll, relief, ledger.SkimEvents);
            ledger.LastLoyaltyDelta = delta;
            ledger.LastLoyaltyTime = now;
            return delta;
        }

        [HarmonyPatch(typeof(BehTryToEatCityFood), "execute", new[] { typeof(Actor) })]
        private static class FoodMarketPatch
        {
            private struct FoodState
            {
                internal int MoneyBefore;
                internal int FoodBefore;
                internal City City;
                internal int MarketPrice;
                internal int MunicipalSubsidy;
                internal bool RoyalSubsidized;
                internal bool EligiblePayer;
            }

            [HarmonyPriority(Priority.Normal)]
            private static void Prefix(Actor __0, out FoodState __state)
            {
                __state = default;
                if (!Enabled || CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady())
                    return;
                var actor = __0;
                var city = actor?.city;
                if (actor == null || city == null || !actor.isAlive() || !city.isAlive() || !actor.isKingdomCiv())
                    return;
                if (actor.isFoodFreeForThisPerson())
                    return;

                int foodBefore = city.countFoodTotal();
                if (foodBefore <= 0) return;

                var foodItem = city.getFoodItem(actor.subspecies, actor.data?.favorite_food);
                int baseCost = foodItem != null ? Math.Max(1, foodItem.money_cost) : 1;
                int marketPrice = MarketPricing.FoodPrice(
                    baseCost, foodBefore, city.getPopulationPeople(),
                    ReadTradeProsperity(city), StanceOf(city));

                __state = new FoodState
                {
                    MoneyBefore = actor.money,
                    FoodBefore = foodBefore,
                    City = city,
                    MarketPrice = marketPrice,
                    EligiblePayer = true
                };

                if (actor.money < marketPrice)
                {
                    var kingdom = city.kingdom;
                    int cityGold = city.getResourcesAmount("gold");
                    int cityReserve = ParliamentaryPayroll.MunicipalReserve != null
                        ? ParliamentaryPayroll.MunicipalReserve(city) : 20;
                    int royalGold = ParliamentaryPayroll.TreasuryBound && kingdom != null
                        ? ParliamentaryPayroll.TreasuryBalance(kingdom) : 0;
                    int royalReserve = ParliamentaryPayroll.TreasuryBound && kingdom != null
                        ? ParliamentaryPayroll.TreasuryReserve(kingdom) : 0;

                    var source = MarketPricing.SelectFoodRelief(
                        actor.money, marketPrice, HasFoodReliefPolicy(kingdom), StanceOf(city),
                        cityGold, cityReserve, royalGold, royalReserve, out int subsidy);
                    if (source == ReliefFundingSource.Municipal && subsidy > 0)
                    {
                        city.takeResource("gold", subsidy);
                        actor.addMoney(subsidy);
                        LedgerFor(city).ReliefEvents++;
                        var al = LedgerForActor(actor.getID());
                        if (al != null) al.ReliefReceived++;
                        if (!actor.hasHappinessEntry(HappyRelief, 30f))
                            actor.changeHappiness(HappyRelief, 0);
                        __state.MunicipalSubsidy = subsidy;
                        __state.MoneyBefore = actor.money;
                    }
                    else if (source == ReliefFundingSource.Royal && subsidy > 0 && ParliamentaryPayroll.TreasuryBound)
                    {
                        ParliamentaryPayroll.TreasuryAdjust(kingdom, -subsidy);
                        actor.addMoney(subsidy);
                        LedgerFor(city).ReliefEvents++;
                        var al = LedgerForActor(actor.getID());
                        if (al != null) al.ReliefReceived++;
                        if (!actor.hasHappinessEntry(HappyRelief, 30f))
                            actor.changeHappiness(HappyRelief, 0);
                        __state.RoyalSubsidized = true;
                        __state.MoneyBefore = actor.money;
                    }
                    else if (!actor.hasHappinessEntry(HappyHardship, 30f))
                    {
                        actor.changeHappiness(HappyHardship, 0);
                    }
                }
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Actor __0, bool __runOriginal, ref FoodState __state)
            {
                if (!__runOriginal || !__state.EligiblePayer || !Enabled || CashSettlementAuthority.Blocked)
                    return;
                var actor = __0;
                var city = __state.City;
                if (actor == null || city == null || !actor.isAlive() || !city.isAlive())
                    return;

                int vanillaSpent = __state.MoneyBefore - actor.money;
                if (vanillaSpent <= 0)
                {
                    if (actor.money < __state.MarketPrice && !actor.hasHappinessEntry(HappyHardship, 30f))
                        actor.changeHappiness(HappyHardship, 0);
                    return;
                }

                int targetSpend = Math.Min(__state.MoneyBefore, __state.MarketPrice);
                int delta = targetSpend - vanillaSpent;
                if (delta > 0 && actor.hasEnoughMoney(delta))
                    actor.spendMoney(delta);
                else if (delta < 0)
                    actor.addMoney(-delta);

                int actualSpent = Math.Max(0, __state.MoneyBefore - actor.money);
                if (__state.RoyalSubsidized)
                {
                    if (actualSpent > 0 && city.hasStorages())
                        city.addResourcesToRandomStockpile("gold", actualSpent);
                }
                else
                {
                    int netRevenue = Math.Max(0, actualSpent - __state.MunicipalSubsidy);
                    if (netRevenue > 0)
                        DepositMarketRevenue(city, netRevenue);
                }
            }
        }

        [HarmonyPatch(typeof(BehActorTryToTakeItemFromCity), "execute", new[] { typeof(Actor) })]
        private static class PersonalEquipmentPatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Actor __0, ref BehResult __result)
            {
                if (!Enabled || CashSettlementAuthority.Blocked || !CashSettlementAuthority.WorldReady())
                    return true;
                var actor = __0;
                var city = actor?.city;
                if (actor == null || city == null || !actor.isAlive() || !city.isAlive() ||
                    !actor.isKingdomCiv() || !actor.isAdult() || !actor.understandsHowToUseItems() ||
                    actor.equipment == null || city.data?.equipment == null)
                    return true;
                if (actor.isWarrior() || actor.isKing() || actor.isCityLeader())
                    return true;

                int food = city.countFoodTotal();
                int pop = city.getPopulationPeople();
                float prosperity = ReadTradeProsperity(city);
                var stance = StanceOf(city);

                var offers = new List<MarketOffer>();
                var items = new List<Item>();
                var lists = new List<List<long>>();
                int scanned = 0;

                foreach (var storageList in city.data.equipment.getAllEquipmentLists())
                {
                    if (storageList == null || storageList.Count == 0) continue;
                    int limit = Math.Min(storageList.Count, 12);
                    for (int i = 0; i < limit && scanned < 48; i++, scanned++)
                    {
                        var item = World.world.items.get(storageList[i]);
                        if (item == null || item.isBroken() || IsProtectedMilitaryArms(item)) continue;
                        var asset = item.getAsset();
                        if (asset == null) continue;
                        var slot = actor.equipment.getSlot(asset.equipment_type);
                        if (slot == null) continue;
                        int curVal = slot.isEmpty() ? 0 : slot.getItem().getValue();
                        int candVal = item.getValue();
                        if (candVal <= curVal) continue;
                        int price = MarketPricing.EquipmentPrice(candVal, asset.cost_gold, food, pop, prosperity, stance);
                        offers.Add(new MarketOffer(curVal, candVal, price));
                        items.Add(item);
                        lists.Add(storageList);
                    }
                }

                if (PersonalMarket.TrySelectBestAffordable(offers, actor.money, PersonalMarket.DefaultFoodCushion, out int idx))
                {
                    var chosen = items[idx];
                    var sourceList = lists[idx];
                    int price = offers[idx].Price;
                    if (actor.hasEnoughMoney(price) && sourceList.Remove(chosen.getID()))
                    {
                        var slot = actor.equipment.getSlot(chosen.getAsset().equipment_type);
                        Item replaced = slot.isEmpty() ? null : slot.getItem();
                        if (replaced != null) slot.takeAwayItem();
                        slot.setItem(chosen, actor);
                        chosen.clearCity();
                        if (replaced != null)
                            city.data.equipment.addItem(city, replaced, sourceList);
                        city._storage_version++;
                        actor.spendMoney(price);
                        DepositMarketRevenue(city, price);
                        actor.setStatsDirty();

                        LedgerFor(city).Purchases++;
                        var al = LedgerForActor(actor.getID());
                        if (al != null) al.PurchasesMade++;
                        if (!actor.hasHappinessEntry(HappyPurchase, 20f))
                            actor.changeHappiness(HappyPurchase, 0);

                        __result = BehResult.Continue;
                        return false;
                    }
                }

                int commissionPrice = MarketPricing.EquipmentPrice(
                    MarketPricing.CraftCommissionBaseCost, MarketPricing.CraftCommissionBaseCost,
                    food, pop, prosperity, stance);
                if (PersonalMarket.CanCommissionCraft(actor.money, commissionPrice, city.hasResourcesForNewItems()))
                {
                    int cashBeforeCraft = actor.money;
                    if (ItemCrafting.tryToCraftRandomEquipment(actor, city))
                    {
                        int craftSpent = Math.Max(0, cashBeforeCraft - actor.money);
                        if (craftSpent > 0)
                            DepositMarketRevenue(city, craftSpent);
                        LedgerFor(city).Purchases++;
                        var al = LedgerForActor(actor.getID());
                        if (al != null) al.PurchasesMade++;
                        if (!actor.hasHappinessEntry(HappyPurchase, 20f))
                            actor.changeHappiness(HappyPurchase, 0);
                        __result = BehResult.Continue;
                        return false;
                    }
                }

                if (offers.Count > 0)
                {
                    __result = BehResult.Continue;
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(BehRepairEquipment), "execute", new[] { typeof(Actor) })]
        private static class RepairRevenuePatch
        {
            private static void Prefix(Actor __0, out int __state)
            {
                __state = Enabled && __0 != null && __0.isAlive() ? __0.money : -1;
            }

            private static void Postfix(Actor __0, bool __runOriginal, int __state)
            {
                if (!__runOriginal || !Enabled || __state < 0 || __0 == null || !__0.isAlive())
                    return;
                int spent = __state - __0.money;
                if (spent > 0 && __0.city != null && __0.city.isAlive())
                    DepositMarketRevenue(__0.city, spent);
            }
        }
    }
}

using System;
using System.Globalization;
using UnityEngine;

namespace DiplomacyOverhaul
{
    // One principal-only, opt-in public works advance. No ordinary grants are changed.
    internal static partial class ConstructionCredit
    {
        internal const string Policy = "vd_pol_construction_credit";
        const string DebtKey = "vd_construction_credit";
        const int Maximum = 25;
        internal enum Result { Unavailable, Rejected, Accepted, Held }
        internal static bool Ready => Config.game_loaded && !SmoothLoader.isLoading() && World.world?.map_stats != null;
        internal static bool Enabled(Kingdom k) => Owner(k) && Settings.ParliamentEnabled && Buildings.On;
        internal static int Mode(Kingdom k)
        {
            if (!Enabled(k)) return 0;
            k.data.get(Policy, out int mode, 0);
            return mode == 1 ? 1 : 0;
        }
        static bool Owner(Kingdom k) => Ready && k?.data != null && k.isAlive() && k.isCiv() && k.getID() > 0 &&
            ReferenceEquals(World.world.kingdoms?.get(k.getID()), k);
        static bool Owner(City c, Kingdom k) => Owner(k) && c?.data != null && c.isAlive() && !c.isGettingCaptured() &&
            c.getID() > 0 && ReferenceEquals(World.world.cities?.get(c.getID()), c) && ReferenceEquals(c.kingdom, k);
        static string Read(City c)
        {
            c.data.get(DebtKey, out string row, null);
            return row;
        }
        static string Stamp(City c, Kingdom k) => FormattableString.Invariant(
            $"{c.getID()}:{c.data.created_time:R}:{c.data.timestamp_kingdom:R}:{k.getID()}:{k.data.created_time:R}:");
        static void Hold(City c, string stamp, string reason)
        {
            c.data.set(DebtKey, (Read(c) ?? stamp) + "|hold");
            Debug.LogError("[ConstructionCredit] held city=" + c.getID() + ": " + reason);
        }
        static int Gold(City c) => c.getResourcesAmount("gold");
        static int Capacity => AssetManager.resources.get("gold")?.maximum ?? 0;
        static Building Store(City c, int amount, bool incoming)
        {
            if (amount <= 0 || Capacity <= 0 || c.storages == null || c.storages.Count > 32) return null;
            foreach (var b in c.storages)
                if (b != null && b.isUsable() && (incoming ? Capacity - b.getResourcesAmount("gold") :
                    b.getResourcesAmount("gold")) >= amount) return b;
            return null;
        }

        internal static Result Advance(City city, Kingdom lender, BuildingAsset asset, string projectType, int budget)
        {
            if (Mode(lender) == 0 || !Owner(city,lender) || city.isCapitalCity() || asset?.cost == null ||
                city.under_construction_building != null || !string.IsNullOrEmpty(Read(city))) return Result.Unavailable;
            var cost = asset.cost;
            int cityBefore = Gold(city), crownBefore = Treasury.Get(lender), reserve = Armory.MunicipalSpendingReserve(city);
            int amount = DivineDynasties.Credit.ConstructionCreditTerms.Quote(cost.gold, cityBefore, reserve, crownBefore,
                Treasury.Reserve(lender), true, true, false, true);
            if (amount == 0 || amount > budget || city.getResourcesAmount("wood") < cost.wood || city.getResourcesAmount("stone") < cost.stone ||
                city.getResourcesAmount("common_metals") < cost.common_metals) return Result.Unavailable;
            var store = Store(city, amount, true);
            if (store == null) return Result.Unavailable;
            int slotBefore = store.getResourcesAmount("gold");
            string stamp = Stamp(city,lender);
            int woodBefore = city.getResourcesAmount("wood"), stoneBefore = city.getResourcesAmount("stone"),
                metalBefore = city.getResourcesAmount("common_metals");
            var prior = FormattableString.Invariant($"issue:{amount}:{cityBefore}:{crownBefore}:{store.getID()}:{slotBefore}");
            city.data.set(DebtKey, stamp + prior);
            try
            {
                Treasury.Add(lender, -amount);
                store.addResources("gold", amount);
                if (Treasury.Get(lender) != crownBefore - amount || store.getResourcesAmount("gold") != slotBefore + amount ||
                    Gold(city) != cityBefore + amount)
                {
                    Hold(city,stamp,"disbursement did not reconcile");
                    return Result.Held;
                }
                string key = Buildings.WorksKey(projectType);
                int beforeGranted = Buildings.Granted(city,projectType);
                city.data.set(key, beforeGranted + 1);
                var building = ai.behaviours.CityBehBuild.tryToBuild(city, asset);
                if (building == null && city.under_construction_building == null && Gold(city) == cityBefore + amount &&
                    store.getResourcesAmount("gold") == slotBefore + amount && Treasury.Get(lender) == crownBefore - amount &&
                    city.getResourcesAmount("wood") == woodBefore && city.getResourcesAmount("stone") == stoneBefore &&
                    city.getResourcesAmount("common_metals") == metalBefore && Owner(city,lender) && Stamp(city,lender) == stamp)
                {
                    city.data.set(key, beforeGranted);
                    store.takeResource("gold",amount);
                    Treasury.Add(lender,amount);
                    if (Gold(city) == cityBefore && store.getResourcesAmount("gold") == slotBefore && Treasury.Get(lender) == crownBefore)
                    {
                        city.data.removeString(DebtKey);
                        return Result.Rejected;
                    }
                }
                if (building == null || !ReferenceEquals(city.under_construction_building,building) ||
                    !ReferenceEquals(building.asset,asset) || Gold(city) != cityBefore + amount - cost.gold ||
                    city.getResourcesAmount("wood") != woodBefore - cost.wood ||
                    city.getResourcesAmount("stone") != stoneBefore - cost.stone ||
                    city.getResourcesAmount("common_metals") != metalBefore - cost.common_metals ||
                    Treasury.Get(lender) != crownBefore - amount || !Owner(city,lender) || Stamp(city,lender) != stamp)
                {
                    Hold(city,stamp,"native construction or compensation did not reconcile");
                    return Result.Held;
                }
                city.data.set(DebtKey, stamp + amount.ToString(CultureInfo.InvariantCulture));
                Ledger.Log(lender,"vd_ledger_credit_issue",city.name,-amount);
                return Result.Accepted;
            }
            catch (Exception e)
            {
                Hold(city,stamp,e.GetType().Name);
                return Result.Held;
            }
        }

        internal static int Principal(City city, Kingdom lender)
        {
            if (!Owner(city,lender)) return 0;
            string prefix = Stamp(city,lender), record = Read(city);
            return record != null && record.StartsWith(prefix,StringComparison.Ordinal) &&
                int.TryParse(record.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int balance)
                && balance > 0 && balance <= Maximum ? balance : 0;
        }

        [HarmonyLib.HarmonyPatch(typeof(City), nameof(City.setKingdom))]
        static class OwnershipChanged
        {
            static void Prefix(City __instance, Kingdom __0, out object __state)
            {
                __state = Ready && __instance?.kingdom != null && __0 != null && __instance.kingdom != __0 &&
                    __instance.data != null && ReferenceEquals(World.world.cities?.get(__instance.getID()),__instance)
                    ? __instance.kingdom : null;
            }
            static void Postfix(City __instance,object __state)
            {
                if (__state == null || !Ready || ReferenceEquals(__instance.kingdom,__state)) return;
                string debt = Read(__instance);
                if (!string.IsNullOrEmpty(debt) && !debt.EndsWith("|suspended",StringComparison.Ordinal))
                    __instance.data.set(DebtKey,debt+"|suspended");
            }
        }

        // Caller must witness an actual, newly accepted native mined-gold delivery.
        internal static void Repay(City city, Kingdom lender, int nativeReceipt)
        {
            int balance = Principal(city,lender);
            if (balance == 0 || nativeReceipt <= 0) return;
            int cityBefore = Gold(city), crownBefore = Treasury.Get(lender);
            int due = DivineDynasties.Credit.ConstructionCreditTerms.Due(balance,nativeReceipt,cityBefore,
                Armory.MunicipalSpendingReserve(city),int.MaxValue-crownBefore,true,true);
            var store = Store(city,due,false);
            if (store == null) return;
            int slot = store.getResourcesAmount("gold");
            string stamp = Stamp(city,lender);
            try
            {
                city.data.set(DebtKey, stamp + FormattableString.Invariant(
                    $"repay:{balance}:{due}:{cityBefore}:{crownBefore}:{store.getID()}:{slot}"));
                store.takeResource("gold",due);
                if (Gold(city) != cityBefore-due || store.getResourcesAmount("gold") != slot-due)
                {
                    Hold(city,stamp,"repayment debit did not reconcile");
                    return;
                }
                Treasury.Add(lender,due);
                if (Treasury.Get(lender) != crownBefore+due)
                {
                    Hold(city,stamp,"repayment credit did not reconcile");
                    return;
                }
                if (balance == due) city.data.removeString(DebtKey);
                else city.data.set(DebtKey,stamp+(balance-due).ToString(CultureInfo.InvariantCulture));
                Ledger.Log(lender,"vd_ledger_credit_repaid",city.name,due);
            }
            catch (Exception e) { Hold(city,stamp,e.GetType().Name); }
        }
    }
}
using System;
using System.Reflection;
using NeoModLoader;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    // Optional read-only link. The existing Parliament is the only political
    // authority; this addon never sets a policy or reaches into its registry.
    internal static class ParliamentaryPayroll
    {
        private const string ProviderUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private const string ProviderType = "DiplomacyOverhaul.Policies";
        private const string ProviderMethod = "EffectiveCivicPayroll";
        private static bool attempted;
        private static Func<Kingdom, int> effective, schedule;
        internal static int EffectiveSchedule(Kingdom kingdom)
        {
            if (Mode != ExtractionWageMode.Parliament || schedule == null || kingdom == null) return 0;
            int value = schedule(kingdom);
            return value == 1 || value == 2 ? value : 0;
        }
        internal static ExtractionWageMode Mode;
        internal static Func<City,int> MunicipalReserve;
        internal static Func<Kingdom,int> TreasuryBalance, TreasuryReserve;
        internal static Action<Kingdom,int> TreasuryAdjust;
        internal static bool TreasuryBound => TreasuryBalance != null && TreasuryReserve != null && TreasuryAdjust != null;
        private static void BindTreasury(Assembly owner, Type policies)
        {
            var type = owner.GetType("DiplomacyOverhaul.Treasury",false,false);
            if (type == null || policies == null) return;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var get = type.GetMethod("Get",flags,null,new[]{typeof(Kingdom)},null);
            var add = type.GetMethod("Add",flags,null,new[]{typeof(Kingdom),typeof(int)},null);
            var reserve = policies.GetMethod("CivicWageProtectedReserve",flags,null,new[]{typeof(Kingdom)},null);
            if (get?.ReturnType != typeof(int) || add?.ReturnType != typeof(void) || reserve?.ReturnType != typeof(int)
                || get.ContainsGenericParameters || add.ContainsGenericParameters || reserve.ContainsGenericParameters)
                return;
            var g=(Func<Kingdom,int>)Delegate.CreateDelegate(typeof(Func<Kingdom,int>),get,false);
            var a=(Action<Kingdom,int>)Delegate.CreateDelegate(typeof(Action<Kingdom,int>),add,false);
            var f=(Func<Kingdom,int>)Delegate.CreateDelegate(typeof(Func<Kingdom,int>),reserve,false);
            if (g==null || a==null || f==null) return;
            TreasuryBalance=g;TreasuryReserve=f;TreasuryAdjust=a;
        }

        internal static ExtractionWageSponsor EffectiveSponsor(Kingdom kingdom)
        {
            if (Mode != ExtractionWageMode.Parliament)
                return ExtractionWagePolicy.EffectiveSponsor(Mode, null);
            if (!CashSettlementAuthority.WorldReady() || kingdom == null || !kingdom.isAlive() || !kingdom.isCiv())
                return ExtractionWageSponsor.None;

            // Probe on first eligible use, after ordinary loader startup.
            // An unavailable installation cannot appear mid-process; do not
            // search again for every citizen. A loaded provider still decides
            // live local policy on each separate admitted native extraction.
            if (!attempted)
            {
                attempted = true;
                try { effective = Bind(); }
                catch (Exception error) { Unavailable(error); }
                if (effective == null) Unavailable(null);
            }
            if (effective == null)
                return ExtractionWageSponsor.None;
            try
            {
                var selection=ExtractionWagePolicy.EffectiveSponsor(Mode, effective(kingdom));
                return selection==ExtractionWageSponsor.RoyalTreasury && !TreasuryBound ?
                    ExtractionWageSponsor.None : selection;
            }
            catch (Exception error)
            {
                effective = null;
                Unavailable(error);
                return ExtractionWageSponsor.None;
            }
        }

        private static Func<Kingdom, int> Bind()
        {
            ModDeclare declaration = null;
            IMod provider = null;
            foreach (var live in WorldBoxMod.LoadedMods)
            {
                var owner = live == null ? null : live.GetDeclaration();
                if (owner == null || owner.UID != ProviderUid)
                    continue;
                if (provider != null)
                    return null; // Exact same UID advertised by multiple loaded providers.
                declaration = owner;
                provider = live;
            }
            IMod registered;
            if (provider == null || !WorldBoxMod.TryGetLoadedMod(declaration, out registered) ||
                !ReferenceEquals(provider, registered))
                return null;
            var type = provider.GetType().Assembly.GetType(ProviderType, false, false);
            var method = type == null ? null : type.GetMethod(ProviderMethod, BindingFlags.Public | BindingFlags.Static |
                BindingFlags.DeclaredOnly, null, new[]{typeof(Kingdom)}, null);
            if (method == null || method.ReturnType != typeof(int) || method.ContainsGenericParameters)
                return null;
            try { BindTreasury(provider.GetType().Assembly,type); }
            catch (Exception error) { Debug.LogWarning("[CivicPayroll] Treasury mode unavailable: " + error.GetType().Name); }
            Debug.Log("[CivicPayroll] Read-only native Parliament payroll provider bound.");
            var cityReserve = type.GetMethod("CivicMunicipalWageReserve", BindingFlags.Public | BindingFlags.Static |
                BindingFlags.DeclaredOnly, null, new[]{typeof(City)}, null);
            if (cityReserve?.ReturnType == typeof(int) && !cityReserve.ContainsGenericParameters)
                MunicipalReserve = (Func<City,int>)Delegate.CreateDelegate(typeof(Func<City,int>),cityReserve,false);
            var readSchedule = type.GetMethod("EffectiveCivicWageSchedule", BindingFlags.Public | BindingFlags.Static |
                BindingFlags.DeclaredOnly, null, new[]{typeof(Kingdom)}, null);
            if (readSchedule?.ReturnType == typeof(int) && !readSchedule.ContainsGenericParameters)
                schedule = (Func<Kingdom,int>)Delegate.CreateDelegate(typeof(Func<Kingdom,int>),readSchedule,false);
            return (Func<Kingdom, int>)Delegate.CreateDelegate(typeof(Func<Kingdom, int>), method);
        }

        private static bool alerted;
        private static void Unavailable(Exception error)
        {
            if (alerted) return;
            alerted = true;
            Debug.LogWarning("[CivicPayroll] Parliament payroll unavailable for this process; no legacy fallback. " +
                (error == null ? "Expected existing policy authority was not loaded." : error.GetType().Name));
        }
    }
}

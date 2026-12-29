using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    [HarmonyPatch(typeof(Actor), "die", new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) })]
    internal static class CashInheritanceHook
    {
        private const int MaxFamilyMembers = 64;
        private static int witnessed;

        private sealed class Child
        {
            internal Actor Actor;
            internal ActorData Data;
            internal long Id;
        }
        private sealed class Estate
        {
            internal MapStats World;
            internal Actor Donor;
            internal ActorData Data;
            internal Kingdom Kingdom;
            internal Family Family;
            internal long Id;
            internal int Cash, Loot;
            internal readonly Dictionary<long, Child> Children = new Dictionary<long, Child>();
        }

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(Actor __instance, bool __0, AttackType __1, bool __2, out Estate __state)
        {
            __state = null;
            // The build-719 combat lane can give the victim's cash and loot to
            // a killer before die(). Never interpose on a combat or destruction.
            if (__0 || __1 != AttackType.Age || !__2 || CashSettlementAuthority.Blocked ||
                !CashSettlementAuthority.WorldReady() || __instance == null)
                return;

            try
            {
                var actor = __instance;
                var kingdom = actor.kingdom;
                var family = actor.family;
                var data = actor.data;
                var cash = data == null ? 0 : actor.money;
                if (!actor.isAlive() || data == null || data.died_time != 0 || actor.attackedBy != null ||
                    !actor.isKingdomCiv() || kingdom == null || !kingdom.isAlive() ||
                    family == null || !family.isAlive() || family.units == null || family.units.Count > MaxFamilyMembers ||
                    cash <= 0 || cash > VerifiedWalletTransfer.NativeCashCap)
                    return;

                var estate = new Estate { World = World.world.map_stats, Donor = actor, Data = data,
                    Family = family, Kingdom = kingdom, Id = actor.getID(), Cash = cash, Loot = actor.loot };
                if (estate.Id <= 0)
                    return;
                // true: only the existing current-family registry, never the
                // broad native subspecies roster nor a second genealogy store.
                foreach (var member in actor.getChildren(true))
                {
                    if (member == null || member.data == null)
                        continue;
                    var child = new Child { Actor = member, Data = member.data, Id = member.getID() };
                    if (!ValidChild(estate, child))
                        continue;
                    if (estate.Children.Count == EstateShares.MaxHeirs || estate.Children.ContainsKey(child.Id))
                        return; // no incomplete or ambiguous partial roster
                    estate.Children.Add(child.Id, child);
                }
                if (estate.Children.Count == 0 && CivicPayrollMod.ExtendedFamilyInheritance)
                {
                    var spouse = actor.lover;
                    if (spouse != null && spouse.data != null)
                    {
                        var sp = new Child { Actor = spouse, Data = spouse.data, Id = spouse.getID() };
                        if (ValidKin(estate, sp, requireSameFamily: false))
                            estate.Children.Add(sp.Id, sp);
                    }
                    if (estate.Children.Count == 0 && family.units != null)
                    {
                        foreach (var member in family.units)
                        {
                            if (member == null || member.data == null) continue;
                            var kin = new Child { Actor = member, Data = member.data, Id = member.getID() };
                            if (!ValidKin(estate, kin, requireSameFamily: true)) continue;
                            if (estate.Children.Count == EstateShares.MaxHeirs || estate.Children.ContainsKey(kin.Id))
                                break;
                            estate.Children.Add(kin.Id, kin);
                        }
                    }
                }
                if (estate.Children.Count > 0)
                    __state = estate;
            }
            catch (Exception error) { CashSettlementAuthority.Hold(error); }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Actor __instance, bool __runOriginal, ref Estate __state)
        {
            var estate = __state;
            __state = null;
            if (!__runOriginal || estate == null || !ReferenceEquals(__instance, estate.Donor) ||
                CashSettlementAuthority.Blocked)
                return;
            try
            {
                // The native death must be done, and its existing death owners
                // must have left these exact wallets untouched. The donor
                // ActorData still exists even though its city/family may be cleared.
                if (!OwnsEstate(estate) || estate.Donor.money != estate.Cash)
                    return;
                var children = new List<EstateShares.Child>(estate.Children.Count);
                foreach (var child in estate.Children.Values)
                    if (ValidRecipient(estate, child))
                        children.Add(new EstateShares.Child { Id = child.Id, Cash = child.Actor.money });
                var shares = EstateShares.Plan(estate.Cash, children);
                if (shares == null)
                    return;

                CashSettlementAuthority.Paying = true;
                try
                {
                    int remaining = estate.Cash;
                    foreach (var share in shares)
                    {
                        var recipient = estate.Children[share.Id];
                        if (!OwnsEstate(estate) || !ValidRecipient(estate, recipient) || estate.Donor.money != remaining ||
                            recipient.Actor.money > VerifiedWalletTransfer.NativeCashCap - share.Amount)
                            break;
                        int receiver = recipient.Actor.money;
                        var state = CashSettlementAuthority.Ledger.Move(share.Amount,
                            () => OwnsEstate(estate) && ValidRecipient(estate, recipient),
                            () => estate.Donor.money, () => recipient.Actor.money,
                            estate.Donor.addMoney, recipient.Actor.addMoney);
                        if (state == VerifiedWalletTransfer.Status.Hold)
                        {
                            CashSettlementAuthority.Hold(null);
                            break;
                        }
                        if (state != VerifiedWalletTransfer.Status.Transferred)
                            break;
                        remaining -= share.Amount;
                        if (++witnessed <= 24)
                            Debug.Log("[CivicPayroll] inherited donor=" + estate.Id + " child=" + recipient.Id +
                                " donor_cash=" + (remaining + share.Amount) + "->" + remaining +
                                " child_cash=" + receiver + "->" + recipient.Actor.money + " cause=Age");
                    }
                }
                finally { CashSettlementAuthority.Paying = false; }
            }
            catch (Exception error) { CashSettlementAuthority.Hold(error); }
        }

        private static bool OwnsEstate(Estate estate) => CashSettlementAuthority.WorldReady() &&
            ReferenceEquals(World.world.map_stats, estate.World) && estate.Kingdom.isAlive() &&
            ReferenceEquals(estate.Donor.data, estate.Data) && estate.Donor.getID() == estate.Id &&
            !estate.Donor.isAlive() && estate.Data.died_time > 0 && estate.Donor.attackedBy == null &&
            estate.Donor.loot == estate.Loot;

        private static bool ValidChild(Estate estate, Child child) =>
            child.Id > 0 && child.Id != estate.Id && child.Actor.isAlive() && child.Actor.isKingdomCiv() &&
            ReferenceEquals(child.Actor.data, child.Data) && child.Actor.getID() == child.Id &&
            ReferenceEquals(child.Actor.kingdom, estate.Kingdom) && ReferenceEquals(child.Actor.family, estate.Family) &&
            child.Actor.isChildOf(estate.Id);

        private static bool ValidKin(Estate estate, Child kin, bool requireSameFamily) =>
            kin.Id > 0 && kin.Id != estate.Id && kin.Actor.isAlive() && kin.Actor.isKingdomCiv() &&
            kin.Actor.isAdult() && ReferenceEquals(kin.Actor.data, kin.Data) && kin.Actor.getID() == kin.Id &&
            ReferenceEquals(kin.Actor.kingdom, estate.Kingdom) &&
            (!requireSameFamily || ReferenceEquals(kin.Actor.family, estate.Family));

        private static bool ValidRecipient(Estate estate, Child candidate) =>
            ValidChild(estate, candidate) ||
            (CivicPayrollMod.ExtendedFamilyInheritance && ValidKin(estate, candidate, requireSameFamily: false));
    }
}

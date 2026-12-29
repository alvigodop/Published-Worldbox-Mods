using System;
using System.Runtime.CompilerServices;
using ai.behaviours;
using HarmonyLib;

namespace DiplomacyOverhaul
{
    internal static partial class ConstructionCredit
    {
        sealed class Parcel
        {
            internal City City;
            internal Kingdom Crown;
            internal Actor Worker;
            internal object World, ActorData, CityData, CrownData;
            internal int Gold;
            internal bool Valid(Actor a) => a != null && ReferenceEquals(Worker,a) &&
                ReferenceEquals(World, global::World.world.map_stats) && ReferenceEquals(a.data,ActorData) &&
                ReferenceEquals(a.city,City) && ReferenceEquals(a.kingdom,Crown) &&
                ReferenceEquals(City.data,CityData) && ReferenceEquals(Crown.data,CrownData) &&
                ReferenceEquals(global::World.world.units?.get(a.getID()), a) && a.isAlive() &&
                a.isKingdomCiv() && Owner(City,Crown);
        }
        static readonly ConditionalWeakTable<ActorBag,Parcel> Mines = new ConditionalWeakTable<ActorBag,Parcel>();
        static int BagGold(ActorBag bag) => bag == null ? 0 : ActorBagExtensions.getResource(bag,"gold");

        [HarmonyPatch(typeof(BehExtractResourcesFromBuilding), nameof(BehExtractResourcesFromBuilding.execute))]
        static class MineWitness
        {
            static void Prefix(Actor __0, out Parcel __state)
            {
                __state = null;
                if (!Ready || __0?.inventory == null || __0.city == null || BagGold(__0.inventory) != 0 ||
                    __0.beh_building_target?.asset?.id != "mineral_gold" || Principal(__0.city,__0.kingdom)==0) return;
                __state = new Parcel {City=__0.city,Crown=__0.kingdom,Worker=__0,World=World.world.map_stats,
                    CityData=__0.city.data, CrownData=__0.kingdom.data, ActorData=__0.data};
            }
            static void Postfix(Actor __0, BehResult __result, Parcel __state)
            {
                if (__state == null || __result != BehResult.Continue || !Ready || !__state.Valid(__0)) return;
                var bag = __0.inventory;
                int gold = BagGold(bag);
                if (gold <= 0 || gold > 100) return;
                __state.Gold = gold;
                Mines.Remove(bag);
                Mines.Add(bag,__state);
            }
        }

        [HarmonyPatch(typeof(ActorBagExtensions), nameof(ActorBagExtensions.add), new Type[] { typeof(ActorBag), typeof(string), typeof(int) })]
        static class AddedGoldById
        {
            static void Prefix(ActorBag __0, string __1) { if (__0 != null && __1 == "gold") Mines.Remove(__0); }
        }

        [HarmonyPatch(typeof(ActorBagExtensions), nameof(ActorBagExtensions.add), new Type[] { typeof(ActorBag), typeof(ResourceContainer) })]
        static class AddedGoldContainer
        {
            static void Prefix(ActorBag __0, ResourceContainer __1) { if (__0 != null && __1.id == "gold") Mines.Remove(__0); }
        }

        [HarmonyPatch(typeof(Actor), nameof(Actor.takeFromInventory))]
        static class TakenGold
        {
            static void Prefix(Actor __instance,string __0)
            {
                if (__0=="gold" && __instance?.inventory != null) Mines.Remove(__instance.inventory);
            }
        }

        [HarmonyPatch(typeof(ActorBagExtensions), nameof(ActorBagExtensions.empty))]
        static class ParcelEmptied
        {
            static void Prefix(ActorBag __0) { if (__0 != null) Mines.Remove(__0); }
        }

        [HarmonyPatch(typeof(Actor), nameof(Actor.giveInventoryResourcesToCity))]
        static class DepositWitness
        {
            sealed class Delivery
            {
                internal Parcel Ore;
                internal ActorBag Bag;
                internal int Before;
            }

            static void Prefix(Actor __instance,out Delivery __state)
            {
                __state=null;
                var bag=__instance?.inventory;
                if (bag == null || !Mines.TryGetValue(bag,out var ore)) return;
                Mines.Remove(bag); // Consume even an unsuccessful attempt; never double charge a delivery.
                if (!Ready || !ore.Valid(__instance) || BagGold(bag)!=ore.Gold) return;
                __state=new Delivery { Ore=ore,Bag=bag,Before=Gold(ore.City) };
            }

            static void Postfix(Actor __instance, Delivery __state)
            {
                if (__state==null || !Ready || !__state.Ore.Valid(__instance) ||
                    !ReferenceEquals(__instance.inventory,__state.Bag) || BagGold(__state.Bag)!=0) return;
                int accepted=Gold(__state.Ore.City)-__state.Before;
                if (accepted>0 && accepted<=__state.Ore.Gold) Repay(__state.Ore.City,__state.Ore.Crown,accepted);
            }
        }
    }
}
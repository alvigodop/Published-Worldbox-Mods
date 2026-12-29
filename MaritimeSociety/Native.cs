using System;
using System.Collections.Generic;
using HarmonyLib;

namespace MaritimeSociety
{
    // Cached exact native accessors. The publicized offline assembly is NOT a
    // runtime access guarantee for a separately compiled NeoModLoader mod.
    internal static class Native
    {
        static readonly AccessTools.FieldRef<MapBox,MapStats> epoch=AccessTools.FieldRefAccess<MapBox,MapStats>("map_stats");
        static readonly AccessTools.FieldRef<Actor,Dictionary<Type,ActorSimpleComponent>> components=AccessTools.FieldRefAccess<Actor,Dictionary<Type,ActorSimpleComponent>>("dict_pre_behaviour");
        static readonly AccessTools.FieldRef<Actor,ActorData> data=AccessTools.FieldRefAccess<Actor,ActorData>("data");
        static readonly AccessTools.FieldRef<Actor,Boat> inside=AccessTools.FieldRefAccess<Actor,Boat>("inside_boat");
        static readonly AccessTools.FieldRef<Actor,bool> aboard=AccessTools.FieldRefAccess<Actor,bool>("is_inside_boat");
        static readonly AccessTools.FieldRef<Actor,bool> attackTarget=AccessTools.FieldRefAccess<Actor,bool>("has_attack_target");
        static readonly AccessTools.FieldRef<ActorSimpleComponent,Actor> actor=AccessTools.FieldRefAccess<ActorSimpleComponent,Actor>("actor");
        static readonly AccessTools.FieldRef<BaseBuildingComponent,Building> building=AccessTools.FieldRefAccess<BaseBuildingComponent,Building>("building");
        static readonly AccessTools.FieldRef<Building,BuildingAsset> asset=AccessTools.FieldRefAccess<Building,BuildingAsset>("asset");
        static readonly AccessTools.FieldRef<Building,Docks> docks=AccessTools.FieldRefAccess<Building,Docks>("component_docks");
        static readonly AccessTools.FieldRef<City,Kingdom> realm=AccessTools.FieldRefAccess<City,Kingdom>("kingdom");
        static readonly AccessTools.FieldRef<Boat,life.taxi.TaxiRequest> taxi=AccessTools.FieldRefAccess<Boat,life.taxi.TaxiRequest>("taxi_request");
        static readonly AccessTools.FieldRef<Boat,HashSet<Actor>> passengers=AccessTools.FieldRefAccess<Boat,HashSet<Actor>>("_passengers");
        static readonly Func<MapBox,bool> paused=Bind<Func<MapBox,bool>>(typeof(MapBox),"isPaused");
        static readonly Func<Actor,bool> usingPath=Bind<Func<Actor,bool>>(typeof(Actor),"isUsingPath");
        static readonly Func<Boat,Actor,bool> hasPassenger=Bind<Func<Boat,Actor,bool>>(typeof(Boat),"hasPassenger",typeof(Actor));
        static readonly Action<Boat,Actor> removePassenger=Bind<Action<Boat,Actor>>(typeof(Boat),"removePassenger",typeof(Actor));
        static readonly Func<WorldTile,bool> goodWater=Bind<Func<WorldTile,bool>>(typeof(WorldTile),"isGoodForBoat");
        static readonly Func<City,ConstructionCost,bool> enough=Bind<Func<City,ConstructionCost,bool>>(typeof(City),"hasEnoughResourcesFor",typeof(ConstructionCost));
        static readonly Action<City,ConstructionCost> spend=Bind<Action<City,ConstructionCost>>(typeof(City),"spendResourcesForBuildingAsset",typeof(ConstructionCost));
        static readonly Func<City,string,bool,bool,bool,TileIsland,Building> getBuilding=Bind<Func<City,string,bool,bool,bool,TileIsland,Building>>(typeof(City),"getBuildingOfType",typeof(string),typeof(bool),typeof(bool),typeof(bool),typeof(TileIsland));
        static readonly Action<Actor,float,bool,AttackType,BaseSimObject,bool,bool,bool> hit=
            Bind<Action<Actor,float,bool,AttackType,BaseSimObject,bool,bool,bool>>(typeof(Actor),"getHit",typeof(float),typeof(bool),typeof(AttackType),typeof(BaseSimObject),typeof(bool),typeof(bool),typeof(bool));
        static Actor wearingHull;
        internal static bool IsHullWear(Actor a)=>ReferenceEquals(wearingHull,a);
        internal static void HullWear(Actor a,int amount){
            var previous=wearingHull;wearingHull=a;
            try{hit(a,amount,false,AttackType.Other,null,false,false,false);}
            finally{wearingHull=previous;}
        }
        internal static readonly Func<Actor,bool> InMagnet=Bind<Func<Actor,bool>>(typeof(Actor),"isInMagnet");
        static readonly Action<Actor,int> xp=Bind<Action<Actor,int>>(typeof(Actor),"addExperience",typeof(int));
        static readonly Action<Actor> clearTasks=Bind<Action<Actor>>(typeof(Actor),"clearTasks");
        static readonly Action<Actor,Boat> embark=Bind<Action<Actor,Boat>>(typeof(Actor),"embarkInto",typeof(Boat));
        static readonly Action<Actor,Boat,WorldTile> disembark=Bind<Action<Actor,Boat,WorldTile>>(typeof(Actor),"disembarkTo",typeof(Boat),typeof(WorldTile));
        static T Bind<T>(Type t,string name,params Type[] args) where T:class =>
            (T)(object)Delegate.CreateDelegate(typeof(T),AccessTools.DeclaredMethod(t,name,args)??throw new MissingMethodException(t.FullName,name));
        // Touch all fields once at load by invoking this no-op method on a non-beforefieldinit type.
        static Native(){}
        internal static void Verify(){}
        internal static MapStats Epoch(MapBox world)=>world==null?null:epoch(world);
        internal static ActorData Data(Actor a)=>a==null?null:data(a);
        // Native teardown can dispose the component dictionary before removing actor data
        // and clearing the alive list. Treat that vessel as unavailable during this window.
        internal static Boat BoatOf(Actor a){
            if(a==null||components(a)==null||!components(a).TryGetValue(typeof(Boat),out var component))return null;
            return component is Boat boat&&ReferenceEquals(actor(boat),a)?boat:null;
        }
        internal static Boat Inside(Actor a)=>a==null?null:inside(a);
        internal static bool Aboard(Actor a)=>a!=null&&aboard(a);
        internal static bool InCombat(Actor a)=>a!=null&&attackTarget(a);
        internal static Actor ActorOf(ActorSimpleComponent c)=>c==null?null:actor(c);
        internal static Building BuildingOf(BaseBuildingComponent c)=>c==null?null:building(c);
        internal static BuildingAsset AssetOf(Building b)=>b==null?null:asset(b);
        internal static Docks DocksOf(Building b)=>b==null?null:docks(b);
        internal static Kingdom Realm(City c)=>c==null?null:realm(c);
        internal static life.taxi.TaxiRequest Taxi(Boat b)=>b==null?null:taxi(b);
        internal static HashSet<Actor> Passengers(Boat b)=>passengers(b);
        internal static bool Paused(MapBox world)=>world==null||paused(world);
        internal static bool UsingPath(Actor a)=>a!=null&&usingPath(a);
        internal static bool HasPassenger(Boat b,Actor a)=>b!=null&&hasPassenger(b,a);
        internal static void RemovePassenger(Boat b,Actor a)=>removePassenger(b,a);
        internal static bool GoodWater(WorldTile t)=>t!=null&&goodWater(t);
        internal static bool Enough(City c,ConstructionCost cost)=>c!=null&&enough(c,cost);
        internal static void Spend(City c,ConstructionCost cost)=>spend(c,cost);
        internal static Building Dock(City c)=>c==null?null:getBuilding(c,"type_docks",true,true,false,null);
        internal static void XP(Actor a,int amount)=>xp(a,amount);
        internal static void ClearTasks(Actor a)=>clearTasks(a);
        internal static void Embark(Actor a,Boat b)=>embark(a,b);
        internal static void Disembark(Actor a,Boat b,WorldTile t)=>disembark(a,b,t);
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        static Type oceanManagerType,shipBaseType,tradeType,fishType,warType,routeType;
        static MethodInfo allShips,fishSpawn,followOcean,moveOcean,routeOcean,tradeCity;
        static FieldInfo tradeOutbound;
        static PropertyInfo pathIndex,tileX,tileY;
        static PropertyInfo managerInstance,managerPorts,managerOwns,managerFishing,wrappedActor,wrapperRealm,wrapperPath;
        static readonly Dictionary<long,object> oceanShips=new Dictionary<long,object>();
        sealed class Port {internal City City;internal CityData Data;internal WorldTile Water;}
        static bool ValidPort(Port p) => p!=null&&ExactCity(p.City)&&ReferenceEquals(p.Data,p.City.data)&&Native.GoodWater(p.Water);
        static readonly Dictionary<long,Port> ports=new Dictionary<long,Port>();
        static int naturalDepth;
        static City naturalCity;
        sealed class NaturalScope {internal int Depth;internal City City;}
        static PropertyInfo Prop(Type t,string name)=>AccessTools.Property(t,name)??throw new MissingMemberException(t.FullName,name);
        static void BindOcean()
        {
            oceanManagerType=RequiredType("OceanBox.Core.OceanManager");
            shipBaseType=RequiredType("OceanBox.Entities.Ships.ShipBase");
            tradeType=RequiredType("OceanBox.Entities.Ships.TradeShip");fishType=RequiredType("OceanBox.Entities.Ships.FishingBoat");
            warType=RequiredType("OceanBox.Entities.Ships.Warship");routeType=RequiredType("OceanBox.Systems.TradeSystem+TradeRoute");
            var tradeSys=RequiredType("OceanBox.Systems.TradeSystem");var fishSys=RequiredType("OceanBox.Systems.FishingSystem");
            if(oceanManagerType.Module.ModuleVersionId!=new Guid("5bf94b53-b011-463f-bb01-a383751baa81"))
                throw new InvalidOperationException("Maritime Society requires the compatible OceanBox dd719.40-c13r1 build.");
            managerInstance=Prop(oceanManagerType,"Instance");managerPorts=Prop(oceanManagerType,"Ports");managerOwns=Prop(oceanManagerType,"OwnsCurrentWorld");
            managerFishing=Prop(oceanManagerType,"Fishing");wrapperRealm=Prop(shipBaseType,"KingdomId");wrappedActor=Prop(shipBaseType,"WrappedActor");
            wrapperPath=Prop(shipBaseType,"CurrentPath");allShips=Required(oceanManagerType,"GetAllShips");
            fishSpawn=Required(fishSys,"SpawnFishingBoat",typeof(int),typeof(int),typeof(string),typeof(Actor));
            Patch(typeof(BuildingAsset),"getRandomBoatAssetToBuild",new[]{typeof(City)},nameof(PreparedAsset),null);
            owner.Patch(Required(typeof(Docks),"buildBoatFromHere",typeof(City)),finalizer:new HarmonyMethod(typeof(Main),nameof(CloseNativeBuild)));
            owner.Patch(Required(typeof(Boat),"unloadPassengers",typeof(WorldTile),typeof(bool)),
                finalizer:new HarmonyMethod(typeof(Main),nameof(CloseUnload)));
            Patch(typeof(Boat),"countPassengers",Type.EmptyTypes,null,nameof(CountPassengers));
            Patch(typeof(Boat),"hasPassengers",Type.EmptyTypes,null,nameof(HasPassengers));
            Patch(oceanManagerType,"OnBoatBuilt",new[]{typeof(City),typeof(Actor)},nameof(OpenCityScope),null,nameof(CloseScope));
            Patch(oceanManagerType,"EnsureBaselineWarships",new[]{typeof(System.Random)},nameof(OpenNaturalScope),null,nameof(CloseScope));
            Patch(tradeSys,"EvaluateTradeRoutes",Type.EmptyTypes,nameof(OpenNaturalScope),null,nameof(CloseScope));
            Patch(oceanManagerType,"SpawnWarship",new[]{typeof(int),typeof(int),typeof(string),typeof(int),typeof(Actor)},nameof(BeforeOceanSpawn),nameof(AfterOceanSpawn));
            Patch(tradeSys,"SpawnTradeShip",new[]{typeof(int),typeof(int),typeof(int),typeof(int),typeof(string),routeType,typeof(Actor),typeof(bool)},nameof(BeforeOceanSpawn),nameof(AfterOceanSpawn));
            Patch(fishSys,"SpawnFishingBoat",new[]{typeof(int),typeof(int),typeof(string),typeof(Actor)},nameof(BeforeOceanSpawn),nameof(AfterOceanSpawn));
            pathIndex=Prop(shipBaseType,"PathIndex");tileX=Prop(shipBaseType,"TileX");tileY=Prop(shipBaseType,"TileY");
            followOcean=Required(shipBaseType,"FollowPath");moveOcean=Required(shipBaseType,"MoveToward",typeof(int),typeof(int));
            routeOcean=Required(shipBaseType,"SetPathTo",typeof(int),typeof(int));
            Patch(shipBaseType,"MoveToward",new[]{typeof(int),typeof(int)},nameof(OceanMove),nameof(AfterOceanMove));
            Patch(shipBaseType,"FollowPath",Type.EmptyTypes,nameof(OceanFollow),nameof(AfterOceanFollow));
            // Derived ship overrides call this base implementation once; never patch both.
            Patch(shipBaseType,"TakeDamage",new[]{typeof(float)},nameof(OceanHullHit),null);
            Patch(shipBaseType,"SetPathTo",new[]{typeof(int),typeof(int)},nameof(OceanRoute),null);
            tradeCity=Required(tradeType,"FindRouteCity",typeof(bool));
            tradeOutbound=AccessTools.Field(tradeType,"_outbound")??throw new MissingFieldException(tradeType.FullName,"_outbound");
            Patch(tradeType,"TryDock",Type.EmptyTypes,nameof(PirateDock),null);
            // OceanBox can exchange without a dock, or continue loading/unloading after a law change.
            // Protect the exact native route endpoints at the actual transaction owners as well.
            Patch(tradeType,"LoadCargo",Type.EmptyTypes,nameof(PirateLoad),null);
            Patch(tradeType,"DeliverCargo",Type.EmptyTypes,nameof(PirateDock),null);
            // Keep the existing cargo/route state when a destination turns hostile mid-dock.
            Patch(tradeType,"TickUnload",Type.EmptyTypes,nameof(PirateDock),null);
            Patch(tradeType,"TickLoad",Type.EmptyTypes,nameof(PirateDock),null);
            Patch(tradeType,"ExchangeGoods",Type.EmptyTypes,nameof(PirateDock),null);
            Patch(RequiredType("OceanBox.Systems.PirateSystem"),"TrySpawnPirate",Type.EmptyTypes,nameof(OrganicPiracy),null);
        }
        static object OceanManager()
        {
            var manager=managerInstance.GetValue(null,null);
            return manager!=null&&(bool)managerOwns.GetValue(manager,null)?manager:null;
        }
        static Actor Wrapped(object wrapper) => wrapper==null?null:wrappedActor.GetValue(wrapper,null) as Actor;
        static void RefreshOcean()
        {
            oceanShips.Clear();ports.Clear();
            var manager=OceanManager();if(manager==null)return;
            var list=allShips.Invoke(manager,null) as IEnumerable;
            if(list!=null)foreach(var w in list){var a=Wrapped(w);if(Current(a))oceanShips[a.getID()]=w;}
            var records=managerPorts.GetValue(manager,null) as IEnumerable;
            if(records!=null)foreach(var p in records){
                if(p==null)continue;var t=p.GetType();
                long id=(long)AccessTools.Field(t,"CityId").GetValue(p);
                var city=World.world.cities.get(id);if(!ExactCity(city))continue;
                var tile=World.world.GetTile((int)AccessTools.Field(t,"TileX").GetValue(p),(int)AccessTools.Field(t,"TileY").GetValue(p));
                if(tile!=null)ports[id]=new Port{City=city,Data=city.data,Water=tile};
            }
        }
        static City OceanHome(Vessel s)
        {
            if(!oceanShips.TryGetValue(s.Id,out var w)||!ReferenceEquals(Wrapped(w),s.Actor)||!ReferenceEquals(s.Data,Native.Data(s.Actor)))return null;
            string key=wrapperRealm.GetValue(w,null) as string;
            bool affiliated=long.TryParse(key,NumberStyles.Integer,CultureInfo.InvariantCulture,out long realm)&&realm>0;
            City home=null;int best=int.MaxValue;
            foreach(var p in ports.Values)if(ValidPort(p)&&(affiliated?Native.Realm(p.City).getID()==realm:Distance(s.Actor.current_tile,p.Water)<=6)){
                int distance=Distance(s.Actor.current_tile,p.Water);
                if(distance<best){best=distance;home=p.City;}
            }
            return home;
        }
        static City PirateHome(Vessel s) {
            return ports.Values.Where(p=>ValidPort(p)&&MaritimeRules.CanTrade(Treatment(Native.Realm(p.City))))
                .OrderByDescending(p=>Treatment(Native.Realm(p.City))==PiratePolicy.Friendly)
                .ThenBy(p=>Distance(s.Actor.current_tile,p.Water)).Select(p=>p.City).FirstOrDefault();
        }
        static WorldTile HomeWater(Vessel s,City home)
        {
            if(!ExactCity(home))return null;
            if(ports.TryGetValue(home.getID(),out var p)&&ValidPort(p)&&ReferenceEquals(p.City,home))return p.Water;
            var dock=Native.Dock(home);
            if(Native.DocksOf(dock)?.tiles_ocean!=null)
                foreach(var tile in Native.DocksOf(dock).tiles_ocean)if(tile!=null&&Native.GoodWater(tile))return tile;
            if(s.Kind==VesselClass.Fishing&&s.MooringX>=0&&s.MooringX<MapBox.width&&s.MooringY>=0&&s.MooringY<MapBox.height){
                var mooring=World.world.GetTile(s.MooringX,s.MooringY);
                if(Native.GoodWater(mooring)&&Shore(mooring,home)!=null)return mooring;
            }
            return null;
        }
        static void SetOceanAffiliation(Vessel s,string realm)
        {
            if(oceanShips.TryGetValue(s.Id,out var w)&&ReferenceEquals(Wrapped(w),s.Actor)&&ReferenceEquals(Native.Data(s.Actor),s.Data)&&!string.Equals(wrapperRealm.GetValue(w,null) as string,realm,StringComparison.Ordinal))wrapperRealm.SetValue(w,realm,null);
        }
        static void OpenNaturalScope(out NaturalScope __state){__state=new NaturalScope{Depth=naturalDepth,City=naturalCity};naturalDepth++;}
        static void OpenCityScope(City __0,out NaturalScope __state){OpenNaturalScope(out __state);naturalCity=__0;}
        static Exception CloseScope(NaturalScope __state,Exception __exception)
        {
            if(__state!=null){naturalDepth=__state.Depth;naturalCity=__state.City;}
            return __exception;
        }
        static City Origin(object[] args,VesselClass kind)
        {
            if(ExactCity(naturalCity))return naturalCity;
            if(kind==VesselClass.Trade&&args.Length>5&&args[5]!=null){
                var id=(long)AccessTools.Field(routeType,"OriginCityId").GetValue(args[5]);
                var city=World.world.cities.get(id);if(ExactCity(city))return city;
            }
            if(args.Length<3)return null;
            var tile=World.world.GetTile((int)args[0],(int)args[1]);
            if(tile==null)return null;
            string key=args[kind==VesselClass.Trade?4:2] as string;
            if(!long.TryParse(key,out long realm)||realm<=0)return null;
            Port best=null;int distance=8;
            foreach(var p in ports.Values)if(ValidPort(p)&&Native.Realm(p.City).getID()==realm&&Distance(tile,p.Water)<distance){
                best=p;distance=Distance(tile,p.Water);
            }
            return best?.City;
        }
        static bool BeforeOceanSpawn(MethodBase __originalMethod,object[] __args,ref object __result,out BuildWork __state)
        {
            __state=null;
            if(!modEnabled||faulted||naturalDepth==0)return true; // restore and explicit god powers retain their native route.
            var kind=__originalMethod.Name=="SpawnWarship"?VesselClass.Warship:
                __originalMethod.Name=="SpawnTradeShip"?VesselClass.Trade:VesselClass.Fishing;
            int existingIndex=kind==VesselClass.Trade?6:kind==VesselClass.Warship?4:3;
            if(__args[existingIndex] is Actor)return true; // wrapping an existing native actor is never new construction.
            try{
                if(Ready&&EnsureEpoch()){
                    var city=Origin(__args,kind);
                    if(ExactCity(city)){
                        var water=World.world.GetTile((int)__args[0],(int)__args[1]);
                        var site=Shore(water,city);
                        __state=PrepareBuild(city,kind,"ocean",site);
                        if(__state!=null)return true;
                    }
                }
                // Trade evaluation reads HasLiveActor even when its spawner cannot create a native actor.
                // Return the same native unbound TradeShip shape instead of creating/registering a phantom vessel.
                if(kind==VesselClass.Trade)
                    __result=Activator.CreateInstance(tradeType,new[]{__args[0],__args[1],__args[2],__args[3],__args[4]});
                else __result=null;
                return false;
            }catch(Exception e){Fail(e);return false;}
        }
        static void AfterOceanSpawn(object __result,BuildWork __state)
        {
            if(__state==null||__result==null)return;
            try{
                var ship=Wrapped(__result);
                if(Current(ship)){CompleteBuild(__state,ship,false);oceanShips[ship.getID()]=__result;}
            }catch(Exception e){Fail(e);}
        }
        static void LaunchCoastal(BuildWork w,WorldTile water)
        {
            var manager=OceanManager();if(manager==null)return;
            var fish=managerFishing.GetValue(manager,null);if(fish==null)return;
            var wrapper=fishSpawn.Invoke(fish,new object[]{water.x,water.y,Native.Realm(w.City).getID().ToString(CultureInfo.InvariantCulture),null});
            var actor=Wrapped(wrapper);
            if(Current(actor)){CompleteBuild(w,actor,false);oceanShips[actor.getID()]=wrapper;}
        }
        static void ReturnNative(Vessel s,WorldTile target) {
            if(oceanShips.TryGetValue(s.Id,out var wrapper))
                routeOcean.Invoke(wrapper,new object[]{target.x,target.y});
            else s.Actor.goTo(target,false,false,false,0);
        }
        static bool HasOceanPath(object wrapper) =>
            wrapperPath.GetValue(wrapper,null) is IList path&&path.Count>(int)pathIndex.GetValue(wrapper,null);
        sealed class BonusStep {
            internal Vessel Ship;internal int X,Y;
        }
        static bool OceanStep(object wrapper,Vessel s,out BonusStep bonus)
        {
            bonus=null;
            if(s==null)return true;
            if(!CanMove(s))return false;
            if(s.ExtraStep)return true;
            int steps=MaritimeRules.MovementSteps(s.Multiplier,ref s.OceanCredit);
            if(steps==2)bonus=new BonusStep{Ship=s,X=(int)tileX.GetValue(wrapper,null),Y=(int)tileY.GetValue(wrapper,null)};
            return steps!=0;
        }
        static bool OceanMove(object __instance,int __0,int __1,out BonusStep __state)
        {
            __state=null;if(!Ready)return true;
            var s=FindVessel(Wrapped(__instance));
            if(s!=null&&!s.ExtraStep) {
                if(!CanMove(s))return false;
                var dest=World.world.GetTile(__0,__1);
                if(!SafeDestination(s,dest))return false;
                // TradeShip.SailRoute falls back to direct steps if SetPathTo was denied.
                if(s.Plan.First!=null&&!s.Plan.First.Near(__0,__1,2)&&!Native.InCombat(s.Actor)&&
                    s.Kind==VesselClass.Trade&&s.Boarded(ActorBy(s.Captain)))return false;
                if(s.AtPort&&s.Plan.First==null&&!AdmitRoute(s,dest))return false;
            }
            return OceanStep(__instance,s,out __state);
        }
        static bool OceanFollow(object __instance,ref bool __result,out BonusStep __state)
        {
            __state=null;if(!Ready)return true;var s=FindVessel(Wrapped(__instance));
            if(s==null||!HasOceanPath(__instance)||OceanStep(__instance,s,out __state))return true;
            __result=true;return false;
        }
        // Re-enter the same guarded native operation only after an actual step.
        // A blocked tile, completed path or traffic wait never earns a second attempt.
        static bool Moved(object wrapper,BonusStep step) =>
            step!=null&&Ready&&CanMove(step.Ship)&&ReferenceEquals(step.Ship.Actor,Wrapped(wrapper))&&
            (step.X!=(int)tileX.GetValue(wrapper,null)||step.Y!=(int)tileY.GetValue(wrapper,null));
        static void AfterOceanMove(object __instance,int __0,int __1,BonusStep __state) {
            if(!Moved(__instance,__state)||((int)tileX.GetValue(__instance,null)==__0&&(int)tileY.GetValue(__instance,null)==__1))return;
            __state.Ship.ExtraStep=true;
            try{moveOcean.Invoke(__instance,new object[]{__0,__1});}
            finally{__state.Ship.ExtraStep=false;}
        }
        static void AfterOceanFollow(object __instance,ref bool __result,BonusStep __state) {
            if(!__result||!Moved(__instance,__state)||!HasOceanPath(__instance))return;
            __state.Ship.ExtraStep=true;
            try{__result=(bool)followOcean.Invoke(__instance,null);}
            finally{__state.Ship.ExtraStep=false;}
        }
        static bool OceanRoute(object __instance,int __0,int __1)
        {
            if(!Ready)return true;var s=FindVessel(Wrapped(__instance));
            return s==null||AdmitRoute(s,World.world.GetTile(__0,__1));
        }
        static void OceanHullHit(object __instance,ref float __0) => __0=ExperiencedHullHit(Wrapped(__instance),__0);
        static bool OrganicPiracy()=>!modEnabled||faulted; // mutiny is the natural creation path; don't suppress restore or explicit spawn.
        static bool PirateEndpoint(object wrapper,bool loading)
        {
            if(!modEnabled||faulted)return true;
            var actor=Wrapped(wrapper);
            if(!Current(actor)||!IsPirateShip(actor))return true;
            bool outbound=(bool)tradeOutbound.GetValue(wrapper);
            var city=tradeCity.Invoke(wrapper,new object[]{loading?outbound:!outbound}) as City;
            return ExactCity(city)&&MaritimeRules.CanTrade(Treatment(Native.Realm(city)));
        }
        static bool PirateDock(object __instance) => PirateEndpoint(__instance,false);
        static bool PirateLoad(object __instance) => PirateEndpoint(__instance,true);
    }
}

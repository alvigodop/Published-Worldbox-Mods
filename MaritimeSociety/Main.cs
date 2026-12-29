using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;
using ai.behaviours;

namespace MaritimeSociety
{
    public sealed partial class Main : BasicMod<Main>
    {
        internal const string Prefix = "driftai.maritime.";
        internal const string CrewTrait = "ms_crew", BuilderTrait = "ms_shipbuilder";
        const string WorkTask = "ms_maritime_work";
        static Harmony owner;
        static bool modEnabled, faulted;
        static MapStats epoch;
        static float nextPulse, nextScan;
        static int cursor;
        static readonly Dictionary<long,Actor> people = new Dictionary<long,Actor>();
        static readonly Dictionary<long,List<Actor>> residents = new Dictionary<long,List<Actor>>();
        static readonly Dictionary<long,Vessel> fleet = new Dictionary<long,Vessel>();
        static readonly List<Vessel> ships = new List<Vessel>();
        static readonly Dictionary<long,List<Vessel>> homeFleet = new Dictionary<long,List<Vessel>>();
        static readonly int[] worldHulls=new int[4],worldVacant=new int[4],unrecordedHulls=new int[4];
        static bool fleetReady;
        static readonly Dictionary<long,Journey> journeys = new Dictionary<long,Journey>();
        static BehaviourTaskActor workTask;
        static bool Ready => modEnabled && !faulted && Config.game_loaded && !SmoothLoader.isLoading() &&
            Native.Epoch(World.world) != null && !Config.paused && !Native.Paused(World.world) && !ScrollWindow.isWindowActive();
        internal static bool Current(Actor a) => Native.Data(a) != null && a.isAlive() && a.getID() > 0 &&
            World.world?.units != null && ReferenceEquals(World.world.units.get(a.getID()), a);
        internal static long ReadLong(BaseSystemData d,string key,long fallback=0) {d.get(Prefix+key,out long value,fallback);return value;}
        internal static int ReadInt(BaseSystemData d,string key,int fallback=0) {d.get(Prefix+key,out int value,fallback);return value;}
        internal static string ReadText(BaseSystemData d,string key,string fallback="") {d.get(Prefix+key,out string value,fallback);return value;}
        internal static void Write(BaseSystemData d,string key,long value) => d.set(Prefix+key,value);
        internal static void Write(BaseSystemData d,string key,int value) => d.set(Prefix+key,value);
        internal static void Write(BaseSystemData d,string key,string value) => d.set(Prefix+key,value);
        internal static int Now => (int)Math.Min(int.MaxValue-10000, Math.Max(0, World.world.getCurWorldTime()));
        internal static string CaptainTrait(VesselClass kind) => "ms_captain_"+kind.ToString().ToLowerInvariant();

        protected override void OnModLoad()
        {
            if(typeof(Actor).Module.ModuleVersionId != new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24"))
                throw new InvalidOperationException("Maritime Society V1 requires WorldBox build 719.");
            owner = new Harmony("driftai.worldbox.maritime-society");
            try {
                Native.Verify();
                BindProviders();
                RegisterAssets();
                Patch(typeof(MapBox),"updateSimulation",new[]{typeof(float)},null,nameof(Pulse));
                Patch(typeof(Actor),"joinCity",new[]{typeof(City)},nameof(PirateCityAdmission),null);
                Patch(typeof(Actor),"joinKingdom",new[]{typeof(Kingdom)},nameof(PirateKingdomAdmission),null);
                Patch(typeof(Actor),"setCity",new[]{typeof(City)},nameof(PirateCityAdmission),null);
                Patch(typeof(Actor),"setKingdom",new[]{typeof(Kingdom)},nameof(PirateKingdomAdmission),null);
                Patch(typeof(BehBoatCheckExistence),"execute",new[]{typeof(Actor)},nameof(CheckDocklessHull),null);
                Patch(typeof(Actor),"getMovementDelta",new[]{typeof(float),typeof(float)},null,nameof(MovementDelta));
                Patch(typeof(Actor),"getHit",new[]{typeof(float),typeof(bool),typeof(AttackType),typeof(BaseSimObject),typeof(bool),typeof(bool),typeof(bool)},nameof(NativeHullHit),nameof(NativeHullHitDone));
                Patch(typeof(Boat),"unloadPassengers",new[]{typeof(WorldTile),typeof(bool)},nameof(BeforeUnload),nameof(AfterUnload));
                Patch(typeof(Actor),"goTo",new[]{typeof(WorldTile),typeof(bool),typeof(bool),typeof(bool),typeof(int)},nameof(BeforeRoute),null);
                Patch(typeof(City),"setCitizenJob",new[]{typeof(Actor)},nameof(KeepMaritimeWork),null);
                Patch(typeof(City),"checkCitizenJob",new[]{typeof(CitizenJobAsset),typeof(City),typeof(Actor)},nameof(OfferNormalMaritimeJob),null);
                Patch(typeof(Docks),"buildBoatFromHere",new[]{typeof(City)},nameof(BeforeNativeBuild),nameof(AfterNativeBuild));
                BindOcean();
                RegisterPolicies();
                InstallInspector();
                InstallBoatMarks();
                modEnabled=true;
                LogInfo("[MaritimeSociety] V2: native work, crews, voyage council, construction and shared treasury bound.");
            } catch(Exception e) {owner.UnpatchSelf();modEnabled=false;throw new InvalidOperationException("Maritime Society dependencies could not be bound; native behavior retained.",e);}
        }
        static void Patch(Type type,string name,Type[] args,string pre,string post,string final=null)
        {
            var target=AccessTools.DeclaredMethod(type,name,args);
            if(target==null)throw new MissingMethodException(type.FullName,name);
            owner.Patch(target,pre==null?null:new HarmonyMethod(typeof(Main),pre),
                post==null?null:new HarmonyMethod(typeof(Main),post),null,
                final==null?null:new HarmonyMethod(typeof(Main),final),null);
        }
        static void Fail(Exception e) {
            if(faulted)return;
            faulted=true; Debug.LogError("[MaritimeSociety] Held after unexpected native error: "+e);
        }
        static void RegisterAssets()
        {
            // Native unaffiliated boats use their asset minimap color, while affiliated boats
            // use the civilization color/icon. Only the native map reads this field.
            foreach(var boatAsset in AssetManager.actor_library.list)
                if(boatAsset.is_boat&&(boatAsset.id.StartsWith("boat_transport",StringComparison.Ordinal)||
                    boatAsset.id.StartsWith("boat_trading",StringComparison.Ordinal))){
                    boatAsset.color_hex="#A0A6AC";boatAsset.color=new Color32(160,166,172,255);
                }
            const string group="ms_maritime";
            if(AssetManager.trait_groups.get(group)==null)
                AssetManager.trait_groups.add(new ActorTraitGroupAsset {id=group,name="trait_group_"+group,color="#6FA9CF"});
            Text("trait_group_"+group,"Maritime Society");
            foreach(VesselClass kind in Enum.GetValues(typeof(VesselClass)))
                Trait(CaptainTrait(kind),kind+" Captain",group,"ui/Icons/iconLeaders");
            Trait(CrewTrait,"Ship Crew",group,"ui/Icons/iconKings");
            Trait(BuilderTrait,"Shipbuilder",group,"ui/Icons/iconLeaders");
            workTask=AssetManager.tasks_actor.get(WorkTask);
            if(workTask==null) {
                var task=new BehaviourTaskActor { id=WorkTask }; task.addBeh(new WorkAction());
                workTask=AssetManager.tasks_actor.add(task);
            }
        }
        static void Text(string id,string text) {
            // Native localization owner (not a separate UI).
            LocalizedTextManager.add(id,text,true,"MaritimeSociety",false);
        }
        static void Trait(string id,string name,string group,string icon)
        {
            if(AssetManager.traits.get(id)==null) AssetManager.traits.add(new ActorTrait {
                id=id,group_id=group,path_icon=icon,rate_birth=0,rate_inherit=0,rate_acquire_grow_up=0,
                spawn_random_trait_allowed=false,needs_to_be_explored=false,rarity=Rarity.R0_Normal
            });
            Text("trait_"+id,name); Text("trait_"+id+"_info","Earned maritime profession. Assignment depends on ship demand and qualifications.");
        }
        static bool EnsureEpoch()
        {
            if(Native.Epoch(World.world)==null)return false;
            if(ReferenceEquals(epoch,Native.Epoch(World.world)))return true;
            epoch=Native.Epoch(World.world);people.Clear();residents.Clear();fleet.Clear();ships.Clear();journeys.Clear();
            homeFleet.Clear();Array.Clear(worldHulls,0,worldHulls.Length);Array.Clear(worldVacant,0,worldVacant.Length);
            Array.Clear(unrecordedHulls,0,unrecordedHulls.Length);fleetReady=false;
            ResetConstruction(); lastJobOffer=null;lastJobOfferTime=0;cursor=0;nextPulse=nextScan=0;return true;
        }
        static void Pulse(MapBox __instance)
        {
            if(!Ready||!ReferenceEquals(__instance,World.world))return;
            try {
                EnsureEpoch();float t=Time.realtimeSinceStartup;
                if(t<nextPulse)return;nextPulse=t+.35f;
                if(t>=nextScan){nextScan=t+2f;Scan();}
                // Limit work by actual vessels; no per-frame actor scans, route retries or per-frame voting.
                for(int i=0;i<Math.Min(16,ships.Count);i++) {
                    if(cursor>=ships.Count)cursor=0;
                    var ship=ships[cursor++];
                    if(Current(ship.Actor)&&ReferenceEquals(ship.Data,Native.Data(ship.Actor))) Service(ship);
                }
                SweepJourneys(); CoastalConstruction();
            } catch(Exception e){Fail(e);}
        }
        static void Scan()
        {
            RefreshOcean();people.Clear();residents.Clear();
            var seen=new HashSet<long>();
            foreach(var a in World.world.units.units_only_alive) {
                if(Native.Data(a)==null||!a.isAlive()||a.getID()<=0)continue;
                long id=a.getID();people[id]=a;
                if(TryClass(a,out var kind)) {
                    seen.Add(id);
                    if(!fleet.TryGetValue(id,out var old)||!ReferenceEquals(old.Actor,a)||!ReferenceEquals(old.Data,Native.Data(a))){
                        fleet[id]=new Vessel(a,kind);
                        // Initial/restored hulls are not births. Later first sightings without
                        // a recorded builder are leads, not claims of a particular spawn source.
                        if(fleetReady&&ReadLong(Native.Data(a),"built_by")<=0){
                            int n=++unrecordedHulls[(int)kind];
                            if((n&(n-1))==0)Debug.Log("[MaritimeSociety] New hull without recorded builder kind="+kind+" actor="+id+" asset="+a.asset.id+" count="+n);
                        }
                    }
                    continue;
                }
                if(a.city==null||!a.isSapient()||!a.isAdult())continue;
                long city=a.city.getID();
                if(!residents.TryGetValue(city,out var list))residents[city]=list=new List<Actor>();
                list.Add(a);
            }
            var stale=new List<long>();foreach(var p in fleet)if(!seen.Contains(p.Key))stale.Add(p.Key);
            foreach(var id in stale){ReleaseVessel(fleet[id]);fleet.Remove(id);}
            ships.Clear();ships.AddRange(fleet.Values);
            homeFleet.Clear();Array.Clear(worldHulls,0,worldHulls.Length);Array.Clear(worldVacant,0,worldVacant.Length);
            foreach(var ship in ships)IndexSupply(ship);
            fleetReady=true;
            foreach(var a in people.Values) {
                long id=ReadLong(Native.Data(a),"assigned");
                if(id>0&&!fleet.ContainsKey(id)) {Write(Native.Data(a),"assigned",0L);Write(Native.Data(a),"offboard_since",0);}
            }
        }
        // Reuse the home index for commissioning and labor. An independent hull
        // at an actual port is also supply there; it is not a new affiliation.
        static void IndexSupply(Vessel ship)
        {
            if(ship.Pirate||!Current(ship.Actor))return;
            int kind=(int)ship.Kind;worldHulls[kind]++;
            if(!ValidOfficer(ship,ActorBy(ship.Captain),true))worldVacant[kind]++;
            long home=ship.Home>0?ship.Home:ship.Actor.city?.getID()??0;
            if(ship.Independent){
                home=0;
                if(ship.AtPort&&ship.LastPort>0){
                    var port=World.world.cities.get(ship.LastPort);
                    if(ExactCity(port)&&Distance(ship.Actor.current_tile,SearchWater(ship,port))<=MaritimeRules.SafeHarborRadius)home=ship.LastPort;
                }
            }
            if(home<=0)return;
            if(!homeFleet.TryGetValue(home,out var local))homeFleet[home]=local=new List<Vessel>();
            local.Add(ship);
        }
        static bool TryClass(Actor a,out VesselClass kind)
        {
            kind=VesselClass.Fishing;string id=a?.asset?.id;
            if(string.IsNullOrEmpty(id))return false;
            if(id=="oceanbox_warship"||id=="oceanbox_pirate_ship"){kind=VesselClass.Warship;return true;}
            if(id=="oceanbox_trade_ship"||id.StartsWith("boat_trading",StringComparison.Ordinal)){kind=VesselClass.Trade;return true;}
            if(id.StartsWith("boat_transport",StringComparison.Ordinal)){kind=VesselClass.Transport;return true;}
            if(id=="boat_fishing"||id=="oceanbox_fishing_boat"||id=="oceanbox_fishing_ship")return true;
            return false;
        }
        static bool ExactCity(City city) => city?.data!=null && city.isAlive() && Native.Realm(city)?.data!=null &&
            Native.Realm(city).isAlive() && Native.Realm(city).isCiv() && ReferenceEquals(World.world.cities.get(city.getID()),city);
        static Actor ActorBy(long id)
        {
            if(id<=0)return null;
            if(people.TryGetValue(id,out var a)&&Current(a)&&a.getID()==id)return a;
            a=World.world.units.get(id);
            return Current(a)&&a.getID()==id?a:null;
        }
        static bool SameRealm(Actor a,City home) => Current(a)&&ExactCity(home)&&ReferenceEquals(a.kingdom,Native.Realm(home));
        static int Distance(WorldTile a,WorldTile b) => a==null||b==null?int.MaxValue:Math.Max(Math.Abs(a.x-b.x),Math.Abs(a.y-b.y));
        static bool Walkable(WorldTile tile) => nativeWalkable(tile);
        static WorldTile Shore(WorldTile tile,City home)
        {
            if(tile==null)return null;
            if(Walkable(tile)&&ReferenceEquals(tile.zone?.city,home))return tile;
            for(int r=1;r<=3;r++)for(int y=tile.y-r;y<=tile.y+r;y++)for(int x=tile.x-r;x<=tile.x+r;x++){
                if(x<0||y<0||x>=MapBox.width||y>=MapBox.height||Math.Max(Math.Abs(x-tile.x),Math.Abs(y-tile.y))!=r)continue;
                var t=World.world.GetTile(x,y);
                if(Walkable(t)&&ReferenceEquals(t.zone?.city,home)&&t.building==null)return t;
            }
            return null;
        }
        static bool KeepMaritimeWork(Actor __0) => !Ready||__0==null||!journeys.TryGetValue(__0.getID(),out var j)||
            !ReferenceEquals(j.Worker,__0)||!__0.isTask(WorkTask);
        static Actor lastJobOffer;
        static int lastJobOfferTime;
        static bool OfferNormalMaritimeJob(City __instance,CitizenJobAsset __0,City __1,Actor __2,ref bool __result)
        {
            // The native priority lists and warrior/food decisions run first.
            // Intercept at most one ordinary job opportunity per actor/time slice.
            if(!Ready||__2==null||!ReferenceEquals(__instance,__1)||
                !AssetManager.citizen_job_library.list_priority_normal.Contains(__0)||
                ReferenceEquals(lastJobOffer,__2)&&lastJobOfferTime==Now)return true;
            lastJobOffer=__2;lastJobOfferTime=Now;
            if(TryMaritimeJob(__instance,__2))return true;
            __result=true;return false;
        }
        static bool TryMaritimeJob(City __instance,Actor __0)
        {
            if(!Ready||__0==null||!ExactCity(__instance))return true;
            // Only truly idle actors, never interrupt current work or critical food/defense.
            if(__instance.isGettingCaptured()||!__instance.hasAnyFood()||
                World.world.wars.hasWars(Native.Realm(__instance))||
                !SameRealm(__0,__instance)||!nativeSafeResident(__0,__instance)||!nativeIdle(__0))return true;
            try{
            long assigned=ReadLong(Native.Data(__0),"assigned");
            if(assigned>0){
                if(fleet.TryGetValue(assigned,out var ship)&&ship.IsOfficer(__0)&&!ship.Boarded(__0)&&
                   ReferenceEquals(PortOf(ship,HomeOf(ship),out var shore),__instance)&&shore!=null&&
                   StartJourney(__0,__instance,shore,ship.Id,false))return false;
                return true;
            }
            if(!homeFleet.TryGetValue(__instance.getID(),out var local))return true;
            foreach(var v in local){
                if(!Current(v.Actor)||!v.AtPort||v.LastPort!=__instance.getID()||v.Captain!=0||!__0.hasTrait(CaptainTrait(v.Kind)))continue;
                var home=HomeOf(v);if(!CanHireAt(v,__instance,home)||!ReferenceEquals(PortOf(v,home,out var shore),__instance)||shore==null)continue;
                var captain=Recruit(v,__instance,shore,true,__0);
                if(captain!=null){v.Captain=captain.getID();v.SaveRoster();return false;}
            }
            if(HasCaptainCredential(__0))return true;
            foreach(var v in local){
                if(!Current(v.Actor)||!v.AtPort||v.LastPort!=__instance.getID()||v.Independent||
                   v.Crew.Count>=MaritimeRules.Crew(v.Kind)||!v.Boarded(ActorBy(v.Captain)))continue;
                var home=HomeOf(v);if(!CanHireAt(v,__instance,home)||!ReferenceEquals(PortOf(v,home,out var shore),__instance)||shore==null)continue;
                var crew=Recruit(v,__instance,shore,false,__0);
                if(crew!=null){v.Crew.Add(crew.getID());v.SaveRoster();return false;}
            }
            return true;
            }catch(Exception e){Fail(e);return true;}
        }
        sealed class Journey {
            internal Actor Worker; internal long WorkerId; internal ActorData Data; internal City Home;internal WorldTile Goal;
            internal long ShipId; internal bool Building,Ordered,Arrived;internal int Deadline;
        }
        sealed class WorkAction : BehaviourActionActor {
            public override BehResult execute(Actor a) {
                if(!Ready||a==null||!journeys.TryGetValue(a.getID(),out var j)||!ReferenceEquals(j.Worker,a)||
                   !ReferenceEquals(j.Data,Native.Data(a))||!SameRealm(a,j.Home)||a.isWarrior()||Now>j.Deadline)return BehResult.Stop;
                try {
                    if(Distance(a.current_tile,j.Goal)<=1){if(!j.Arrived&&j.Building)j.Deadline=Now+150;j.Arrived=true;return BehResult.RepeatStep;}
                    if(!j.Ordered) {
                        j.Ordered=true;
                        if(a.goTo(j.Goal,false,false,false,0)!=ai.ExecuteEvent.True)return BehResult.Stop;
                    }
                    return Native.UsingPath(a)||a.is_moving?BehResult.RepeatStep:BehResult.Stop;
                }catch(Exception e){Fail(e);return BehResult.Stop;}
            }
        }
        static bool StartJourney(Actor a,City c,WorldTile goal,long shipId,bool builder)
        {
            if(!SameRealm(a,c)||!nativeSafeResident(a,c)||!nativeIdle(a)||!Walkable(goal)||
                !ReferenceEquals(a.current_tile?.region?.island,goal.region?.island)||!a.current_tile.reachableFrom(goal)||
                journeys.ContainsKey(a.getID()))return false;
            var j=new Journey {Worker=a,WorkerId=a.getID(),Data=Native.Data(a),Home=c,Goal=goal,ShipId=shipId,Building=builder,Deadline=Now+100};
            journeys[a.getID()]=j;
            try{a.setTask(WorkTask,false,false,true);if(a.isTask(WorkTask))return true;}
            catch(Exception e){Fail(e);}
            journeys.Remove(a.getID());return false;
        }
        static void EndJourney(Journey j,bool clear)
        {
            if(j==null)return;
            if(journeys.TryGetValue(j.WorkerId,out var active)&&ReferenceEquals(active,j))journeys.Remove(j.WorkerId);
            if(clear&&Current(j.Worker)&&ReferenceEquals(j.Data,Native.Data(j.Worker))&&j.Worker.isTask(WorkTask))Native.ClearTasks(j.Worker);
        }
        static void SweepJourneys()
        {
            var expired=new List<Journey>();
            foreach(var j in journeys.Values)if(!Current(j.Worker)||!ReferenceEquals(j.Data,Native.Data(j.Worker))||
                !SameRealm(j.Worker,j.Home)||Now>j.Deadline||!j.Worker.isTask(WorkTask))expired.Add(j);
            foreach(var j in expired)EndJourney(j,false);
        }
    }
}

using System;
using HarmonyLib;
using UnityEngine;
using ai.behaviours;

namespace DivineDynasties.CivilianEmployment
{
    // One locally scheduled journey at a time. A replacement native order
    // invalidates our lease but is never vetoed or cleared.
    internal static class NativeResidentJourney
    {
        const string TaskId="driftai_civilian_resident_migration";
        static BehaviourTaskActor task;
        static Session active;
        static bool bound;
        internal static bool Busy => active!=null;

        sealed class Session
        {
            internal MapBox World;
            internal MapStats Epoch;
            internal Actor Actor;
            internal ActorData Data;
            internal City Home, Target;
            internal CityData HomeData, TargetData;
            internal Kingdom Realm;
            internal WorldTile Start, Goal;
            internal double Started;
            internal Vector2 LastPosition;
            internal bool Issuing, Issued, Superseded, Teleported;
            internal int SmoothSteps;
        }

        sealed class WalkAction : BehaviourActionActor
        {
            public override BehResult execute(Actor actor) => Advance(actor);
        }

        internal static bool Bind(Harmony owner)
        {
            var go=AccessTools.DeclaredMethod(typeof(ActorMove),"goTo",new[]{
                typeof(Actor),typeof(WorldTile),typeof(bool),typeof(bool),typeof(bool),typeof(int)});
            var teleport=AccessTools.DeclaredMethod(typeof(Actor),"setCurrentTilePosition",new[]{typeof(WorldTile)});
            var step=AccessTools.DeclaredMethod(typeof(Actor),"u10_checkSmoothMovement",new[]{typeof(float)});
            if(owner==null || bound || go==null || teleport==null || step==null) return false;
            try {
                owner.Patch(go,prefix:new HarmonyMethod(typeof(NativeResidentJourney),nameof(BeforeOrder)));
                owner.Patch(teleport,postfix:new HarmonyMethod(typeof(NativeResidentJourney),nameof(AfterTeleport)));
                owner.Patch(step,postfix:new HarmonyMethod(typeof(NativeResidentJourney),nameof(AfterSmooth)));
                bound=true;
                return true;
            } catch {
                owner.UnpatchSelf();
                return false;
            }
        }

        internal static bool Begin(MapBox world, Actor actor, City target, WorldTile goal)
        {
            if (!bound || Config.paused || SmoothLoader.isLoading() || !Config.game_loaded) return false;
            Sweep(world);
            if (active!=null || !NativeResidentAdmission.Read(world,actor,target,out var home,out _,out _) ||
                goal?.zone?.city!=target || !NativeResidentDestination.Walkable(goal) ||
                goal.region?.island==null || !ReferenceEquals(goal.region.island,actor.current_tile?.region?.island))
                return false;
            var library=AssetManager.tasks_actor;
            if (library==null) return false;
            var existing=library.get(TaskId);
            if (existing!=null && !ReferenceEquals(existing,task)) return false;
            if (existing==null) {
                var newTask=new BehaviourTaskActor {id=TaskId};
                newTask.addBeh(new WalkAction());
                task=library.add(newTask);
            }
            if (task==null) return false;
            var s=new Session {World=world,Epoch=world.map_stats,Actor=actor,Data=actor.data,
                Home=home,Target=target,HomeData=home.data,TargetData=target.data,Realm=home.kingdom,
                Start=actor.current_tile,Goal=goal,Started=world.getCurWorldTime(),LastPosition=actor.current_position};
            active=s;
            try {
                actor.setTask(TaskId,false,false,true);
                if (OwnsTask(s)) return true;
            } catch (Exception) {
                Cancel(s,false);
                return false;
            }
            Cancel(s,false);
            return false;
        }

        internal static void Sweep(MapBox world)
        {
            var s=active;
            if(s==null) return;
            if(!ReferenceEquals(world,s.World) || !Current(s)) Cancel(s,false);
            else if(!OwnsTask(s) || s.Teleported || s.Superseded) Cancel(s,false);
            else if(world.getCurWorldTime()-s.Started>60.0) Cancel(s,true);
        }

        static bool Current(Session s) =>
            ReferenceEquals(s.World,World.world) && ReferenceEquals(s.World.map_stats,s.Epoch) &&
            ReferenceEquals(s.Actor.data,s.Data) && ReferenceEquals(s.Home.data,s.HomeData) &&
            ReferenceEquals(s.Target.data,s.TargetData) &&
            ReferenceEquals(s.World.units.get(s.Actor.getID()),s.Actor) &&
            ReferenceEquals(s.World.cities.get(s.Home.getID()),s.Home) &&
            ReferenceEquals(s.World.cities.get(s.Target.getID()),s.Target);
        static bool OwnsTask(Session s)=>ReferenceEquals(s.Actor.ai?.task,task);
        static bool StillEligible(Session s)=>
            Current(s) && NativeResidentAdmission.SafeResident(s.Actor,s.Home) &&
            ReferenceEquals(s.Actor.city,s.Home) && ReferenceEquals(s.Home.kingdom,s.Realm) &&
            ReferenceEquals(s.Target.kingdom,s.Realm) && ReferenceEquals(s.Actor.kingdom,s.Realm) &&
            s.Home.isAlive() && s.Target.isAlive() && s.Realm.isAlive() &&
            !s.Home.isGettingCaptured() && !s.Target.isGettingCaptured() && !s.World.wars.hasWars(s.Realm) &&
            s.Target.hasFreeHouseSlots() && s.Target.isPossibleToJoin(s.Actor) &&
            ReferenceEquals(s.Goal.zone?.city,s.Target) && NativeResidentDestination.Walkable(s.Goal);

        static BehResult Advance(Actor actor)
        {
            var s=active;
            if(s==null || !ReferenceEquals(actor,s.Actor)) return BehResult.Stop;
            try {
                if(!OwnsTask(s) || s.Superseded || s.Teleported || !StillEligible(s) ||
                    s.World.getCurWorldTime()-s.Started>60.0)
                {Cancel(s,true);return BehResult.Stop;}
                if(!s.Issued)
                {
                    if(!ReferenceEquals(actor.current_tile,s.Start) || actor.isUsingPath() ||
                        actor.is_moving || actor.tile_target!=null)
                    {Cancel(s,false);return BehResult.Stop;}
                    s.Issued=s.Issuing=true;
                    ai.ExecuteEvent result;
                    try {result=actor.goTo(s.Goal,false,false,false,0);}
                    finally {s.Issuing=false;}
                    var path=actor.current_path;
                    if(result!=ai.ExecuteEvent.True || !actor.isUsingPath() || path==null ||
                        path.Count==0 || path.Count>64 || !ReferenceEquals(path[path.Count-1],s.Goal) ||
                        (actor.current_path_global?.Count??0)!=0)
                    {Cancel(s,true);return BehResult.Stop;}
                    foreach(var tile in path)
                        if(!NativeResidentDestination.Walkable(tile) ||
                            !ReferenceEquals(tile.region?.island,s.Start.region?.island))
                        {Cancel(s,true);return BehResult.Stop;}
                    return BehResult.RepeatStep;
                }
                var tileNow=actor.current_tile;
                var pos=(Vector2)actor.current_position;
                if (s.SmoothSteps>=3 && s.World.getCurWorldTime()>s.Started &&
                    ReferenceEquals(tileNow,s.Goal) && ReferenceEquals(tileNow.zone?.city,s.Target) &&
                    (pos-(Vector2)s.Goal.posV3).sqrMagnitude<=0.25f)
                {
                    // Retire the lease before calling native roster code, even if it throws.
                    active=null;
                    actor.joinCity(s.Target);
                    CivilianMovementObservation.Record(actor.getID(), s.Home.getID(), s.Target.getID(),
                        "labor_migration", s.World.getCurWorldTime());
                    return BehResult.Stop;
                }
                if(!actor.isUsingPath() && !actor.is_moving && actor.tile_target==null)
                {Cancel(s,false);return BehResult.Stop;}
                return BehResult.RepeatStep;
            } catch(Exception) {Cancel(s,false);return BehResult.Stop;}
        }

        static void Cancel(Session s,bool clearOwnedPath)
        {
            if(!ReferenceEquals(active,s)) return;
            active=null;
            if(!clearOwnedPath || !s.Issued || s.Superseded || s.Teleported) return;
            try {
                if(Current(s) && OwnsTask(s)) {
                    s.Actor.clearOldPath();
                    s.Actor.clearTileTarget();
                }
            } catch (Exception) { }
        }

        static void BeforeOrder(Actor __0)
        {
            var s=active;
            if(s!=null && ReferenceEquals(s.Actor,__0) && !s.Issuing) s.Superseded=true;
        }
        static void AfterTeleport(Actor __instance,bool __runOriginal)
        {
            var s=active;
            if(__runOriginal && s!=null && ReferenceEquals(s.Actor,__instance)) s.Teleported=true;
        }
        static void AfterSmooth(Actor __instance,bool __runOriginal)
        {
            var s=active;
            if(!__runOriginal || s==null || !s.Issued || !ReferenceEquals(s.Actor,__instance)) return;
            var pos=(Vector2)__instance.current_position;
            float moved=(pos-s.LastPosition).sqrMagnitude;
            s.LastPosition=pos;
            if(moved>0.000001f && moved<=2.25f && s.SmoothSteps<3) ++s.SmoothSteps;
            else if(moved>2.25f || Single.IsNaN(moved)) s.Teleported=true;
        }
    }
}

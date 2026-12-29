using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using HarmonyLib;
using NeoModLoader.api;

namespace DivineDynasties.OceanBoxTransition
{
    public sealed class Main : BasicMod<Main>
    {
        public static long HeldUpdates { get; private set; }
        public static long ReadyUpdates { get; private set; }

        protected override void OnModLoad()
        {
            if (typeof(Actor).Module.ModuleVersionId != new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24"))
                throw new InvalidOperationException("OceanBox transition guard requires WorldBox build 719.");

            var manager = AccessTools.TypeByName("OceanBox.Core.OceanManager");
            var update = manager == null ? null : AccessTools.DeclaredMethod(manager, "Update", Type.EmptyTypes);
            Guid identity = manager == null ? Guid.Empty : manager.Module.ModuleVersionId;
            string release = identity == new Guid("ed888d89-e94e-4b37-8352-8f202335338e") ? "dd719.24" :
                identity == new Guid("15d7033c-e6be-4f52-8e7b-4a5c14219f0b") ? "dd719.25" :
                identity == new Guid("e8b3c01f-efd0-43eb-a4ab-55c9ec5272aa") ? "dd719.26" :
                identity == new Guid("e19ecc47-45a9-40c2-bb77-6821425e9f01") ? "dd719.27" :
                identity == new Guid("d220bfc6-f95a-405b-ae9d-7831d738eb7e") ? "dd719.28-c1" :
                identity == new Guid("cdc7d602-d63e-4966-a83f-63f5d25d619c") ? "dd719.39-c12" :
                identity == new Guid("5bf94b53-b011-463f-bb01-a383751baa81") ? "dd719.40-c13r1" : null;
            if (update == null || update.ReturnType != typeof(void) || release == null)
                throw new InvalidOperationException("OceanBox transition guard requires a reviewed gameplay release.");


            var harmony = new Harmony("driftai.worldbox.oceanbox-transition");
            bool current = release == "dd719.40-c13r1";
            if (current) BindSimulationPause();
            harmony.Patch(update,
                prefix: new HarmonyMethod(typeof(Main), nameof(WorldReady)),
                transpiler: current ? new HarmonyMethod(typeof(Main), nameof(NativePauseGate)) : null);
            if (current)
            {
                BindFailedRouteRetry(harmony, manager.Assembly);
                MarineMovementStability.Bind(manager.Assembly);
                CalibrationGuard.Bind(harmony);
                BindMarineMarkers(harmony);
            }
            LogInfo($"[OceanBoxTransition] Bound OceanBox {release} world readiness.");
        }

        // OceanManager.Update already runs current-world initialization before
        // its manual Config.paused check. Replace only that scheduler gate,
        // never the preceding housekeeping or the native world's pause state.
        static Func<MapBox, bool> nativeMapPaused;
        static Func<bool> rewardedAdShowing;
        static void BindSimulationPause()
        {
            var pause = AccessTools.DeclaredMethod(typeof(MapBox), "isPaused", Type.EmptyTypes);
            var ads = AccessTools.TypeByName("RewardedAds");
            var showing = ads == null ? null : AccessTools.DeclaredMethod(ads, "isShowing", Type.EmptyTypes);
            if (pause == null || pause.IsStatic || pause.ReturnType != typeof(bool) ||
                showing == null || !showing.IsStatic || showing.ReturnType != typeof(bool))
                throw new InvalidOperationException("Native simulation pause contract changed.");
            nativeMapPaused = (Func<MapBox, bool>)Delegate.CreateDelegate(typeof(Func<MapBox, bool>), pause);
            rewardedAdShowing = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), showing);
        }
        internal static bool SimulationPaused()
        {
            var world = World.world;
            // MapBox.Update sets its effective pause from these three live
            // inputs, then all its native simulation batches read isPaused().
            // The OceanManager MonoBehaviour can run before MapBox.Update;
            // include the live inputs to avoid a one-frame window-open leak.
            return world == null || Config.paused || ScrollWindow.isWindowActive() ||
                rewardedAdShowing() || nativeMapPaused(world);
        }
        static System.Collections.Generic.IEnumerable<CodeInstruction> NativePauseGate(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions)
        {
            var code = new System.Collections.Generic.List<CodeInstruction>(instructions);
            var manualPause = AccessTools.PropertyGetter(typeof(Config), "paused");
            var effectivePause = AccessTools.DeclaredMethod(typeof(Main), nameof(SimulationPaused));
            var matches = code.FindAll(c => c.opcode == System.Reflection.Emit.OpCodes.Call && Equals(c.operand, manualPause));
            if (matches.Count != 1 || effectivePause == null)
                throw new InvalidOperationException("OceanBox scheduler pause gate changed.");
            // Retain the original instruction object, labels, exception blocks
            // and conditional return; only its same-signature callee changes.
            matches[0].operand = effectivePause;
            return code;
        }

        // Use the native far-map pixel pass, its cadence and its clearing list.
        // OceanBox clones trading boats with draw_boat_mark=true, although the
        // native limited icon pass is not a guarantee that an icon was drawn.
        // Keep the native icon path for eligible affiliated vessels; use the
        // native pixel layer for the remaining marine actors.
        static void BindMarineMarkers(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UnitLayer), "UpdateDirty"),
                transpiler: new HarmonyMethod(typeof(Main), nameof(MarineMarkerPass)));
        }
        static System.Collections.Generic.IEnumerable<CodeInstruction> MarineMarkerPass(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions)
        {
            var code = new System.Collections.Generic.List<CodeInstruction>(instructions);
            var visible = AccessTools.Field(typeof(ActorAsset), "visible_on_minimap");
            var asset = AccessTools.Field(typeof(Actor), "asset");
            var pixels = AccessTools.Field(typeof(MapLayer), "pixels");
            var previous = AccessTools.Field(typeof(UnitLayer), "prevTiles");
            int at = code.FindIndex(c => c.opcode == System.Reflection.Emit.OpCodes.Ldfld && Equals(c.operand, visible));
            if (at < 2 || !Equals(code[at-1].operand, asset) || !code[at-2].IsLdloc() ||
                !(code[at+1].operand is System.Reflection.Emit.Label) ||
                (code[at+1].opcode != System.Reflection.Emit.OpCodes.Brtrue && code[at+1].opcode != System.Reflection.Emit.OpCodes.Brtrue_S) ||
                pixels == null || previous == null)
                throw new InvalidOperationException("Native unit map pixel contract changed.");
            var loadActor = code[at-2];
            var start = new CodeInstruction(loadActor.opcode, loadActor.operand);
            start.labels.AddRange(loadActor.labels); loadActor.labels.Clear();
            code.InsertRange(at-2, new[] {
                start,
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldfld, pixels),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldfld, previous),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldloc_0),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldloc_1),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldloc_2),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Ldloc_3),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.DeclaredMethod(typeof(Main), nameof(DrawMarineMarker))),
                new CodeInstruction(System.Reflection.Emit.OpCodes.Brtrue, code[at+1].operand)
            });
            return code;
        }
        static bool DrawMarineMarker(Actor actor, Color32[] pixels,
            System.Collections.Generic.List<WorldTile> previous, bool marksBoats, bool culture, bool clan, bool alliance)
        {
            if (culture || clan || alliance || actor?.asset?.id == null ||
                !actor.asset.id.StartsWith("oceanbox_", StringComparison.Ordinal) || !actor.isAlive()) return false;
            if (marksBoats && actor.asset.is_boat && actor.asset.draw_boat_mark &&
                actor.isKingdomCiv() && AssetManager.actor_library.list_only_boat_assets.Contains(actor.asset)) return false;
            var tile = actor.current_tile;
            if (tile == null || actor.isInsideSomething()) return true;
            int index = tile.data.tile_id;
            if ((uint)index >= (uint)pixels.Length) return true;
            previous.Add(tile);
            pixels[index] = actor.kingdom != null && actor.isKingdomCiv()
                ? actor.kingdom.getColor().getColorUnit32() : new Color32(160, 166, 172, 255);
            return true;
        }
        // Failed strict-water searches return an empty list. Do not repeat the
        // same expensive search every scheduler tick when nothing has moved.
        // Successful paths and native movement remain entirely OceanBox-owned.
        const float FailedRetrySeconds = 2f;
        sealed class FailedRoute
        {
            public int X, Y, TargetX, TargetY;
            public float TriedAt;
            public object EmptyPath;
        }
        static ConditionalWeakTable<object, FailedRoute> failedRoutes =
            new ConditionalWeakTable<object, FailedRoute>();
        static object routeWorld;
        static PropertyInfo tileX, tileY, currentPath;
        static FieldInfo worldStats;
        public static long RouteSearches { get; private set; }
        public static long FailedSearches { get; private set; }
        public static long DeferredSearches { get; private set; }
        static void BindFailedRouteRetry(Harmony harmony, Assembly ocean)
        {
            var ship = ocean.GetType("OceanBox.Entities.Ships.ShipBase", true);
            var setPath = AccessTools.DeclaredMethod(ship, "SetPathTo", new[] { typeof(int), typeof(int) });
            worldStats = AccessTools.Field(typeof(MapBox), "map_stats");
            tileX = AccessTools.Property(ship, "TileX");
            tileY = AccessTools.Property(ship, "TileY");
            currentPath = AccessTools.Property(ship, "CurrentPath");
            if (setPath == null || setPath.ReturnType != typeof(void) || tileX == null ||
                tileY == null || currentPath == null || worldStats == null ||
                !typeof(IList).IsAssignableFrom(currentPath.PropertyType))
                throw new InvalidOperationException("OceanBox route retry contract changed.");
            harmony.Patch(setPath, new HarmonyMethod(typeof(Main), nameof(BeforeRouteSearch)),
                new HarmonyMethod(typeof(Main), nameof(AfterRouteSearch)));
        }
        static void ResetRoutes()
        {
            failedRoutes = new ConditionalWeakTable<object, FailedRoute>();
            routeWorld = null;
        }
        static bool BeforeRouteSearch(object __instance, int __0, int __1, out bool __state)
        {
            __state = true;
            var world = World.world;
            if (world == null || !Config.game_loaded || SmoothLoader.isLoading()) return true;
            if (!ReferenceEquals(routeWorld, worldStats.GetValue(world)))
            {
                ResetRoutes();
                routeWorld = worldStats.GetValue(world);
            }
            var path = currentPath.GetValue(__instance) as IList;
            var x = (int)tileX.GetValue(__instance);
            var y = (int)tileY.GetValue(__instance);
            var now = Time.realtimeSinceStartup;
            FailedRoute failed;
            if (path != null && path.Count == 0 &&
                failedRoutes.TryGetValue(__instance, out failed) &&
                ReferenceEquals(failed.EmptyPath, path) &&
                failed.X == x && failed.Y == y && failed.TargetX == __0 && failed.TargetY == __1 &&
                now >= failed.TriedAt && now - failed.TriedAt < FailedRetrySeconds)
            {
                __state = false;
                DeferredSearches++;
                return false;
            }
            failedRoutes.Remove(__instance);
            RouteSearches++;
            return true;
        }
        static void AfterRouteSearch(object __instance, int __0, int __1, bool __state)
        {
            if (!__state || routeWorld == null || World.world == null ||
                !ReferenceEquals(routeWorld, worldStats.GetValue(World.world))) return;
            var path = currentPath.GetValue(__instance) as IList;
            if (path == null || path.Count != 0) return;
            FailedSearches++;
            failedRoutes.Remove(__instance);
            failedRoutes.Add(__instance, new FailedRoute {
                X = (int)tileX.GetValue(__instance), Y = (int)tileY.GetValue(__instance),
                TargetX = __0, TargetY = __1, TriedAt = Time.realtimeSinceStartup, EmptyPath = path
            });
        }

        // Native dimensions survive the clear step. The tile array does not.
        // Wait before starting a scheduler tick, keeping partial jobs out of a cleared world.
        static bool WorldReady()
        {
            if (!Config.game_loaded || SmoothLoader.isLoading())
            {
                if (routeWorld != null) ResetRoutes();
                HeldUpdates++;
                return false;
            }
            ReadyUpdates++;
            return true;
        }
    }
    // Keep the existing ship navigation owner. Only the game's idle patrol
    // selection changes: stable heading, ordinary corner-safe native steps.
    // Build 719 calls calibration before updateMovement. A missing reference
    // here aborts the rest of BatchActors, even for unrelated land actors.
    // Only defer the individual calibration, never the movement batch.
    internal static class CalibrationGuard
    {
        static readonly AccessTools.FieldRef<Actor,EquipmentAsset> Attack = AccessTools.FieldRefAccess<Actor,EquipmentAsset>("_attack_asset");
        static readonly AccessTools.FieldRef<Actor,BaseSimObject> Target = AccessTools.FieldRefAccess<Actor,BaseSimObject>("beh_actor_target");
        static readonly AccessTools.FieldRef<Actor,WorldTile> Destination = AccessTools.FieldRefAccess<Actor,WorldTile>("tile_target");
        static readonly AccessTools.FieldRef<Actor,AiSystemActor> Brain = AccessTools.FieldRefAccess<Actor,AiSystemActor>("ai");
        static readonly AccessTools.FieldRef<AiSystemActor,ai.behaviours.BehaviourActionActor> Action =
            AccessTools.FieldRefAccess<AiSystemActor,ai.behaviours.BehaviourActionActor>("action");
        static readonly AccessTools.FieldRef<BaseSimObject,Actor> Unit = AccessTools.FieldRefAccess<BaseSimObject,Actor>("a");
        static readonly Func<BaseSimObject,bool> IsActor = (Func<BaseSimObject,bool>)Delegate.CreateDelegate(
            typeof(Func<BaseSimObject,bool>),AccessTools.DeclaredMethod(typeof(BaseSimObject),"isActor",Type.EmptyTypes));
        static int attack, brain, actor, position, destination;
        static CalibrationGuard(){}
        internal static void Bind(Harmony harmony)
        {
            var method=AccessTools.DeclaredMethod(typeof(Actor),"checkCalibrateTargetPosition",Type.EmptyTypes);
            if(method==null||method.ReturnType!=typeof(void))throw new InvalidOperationException("Build 719 calibration differs.");
            harmony.Patch(method,prefix:new HarmonyMethod(typeof(CalibrationGuard),nameof(Ready)){priority=Priority.Last});
        }
        static bool Defer(string reason,ref int count)
        {
            // A bounded signal per reason. No actor names, repeated stack traces or retries.
            if(count<int.MaxValue && (++count & (count-1))==0)
                Debug.Log("[OceanBoxTransition] Calibration deferred reason="+reason+" count="+count);
            return false;
        }
        internal static bool Ready(Actor __instance)
        {
            if(Attack(__instance)==null)return Defer("attack",ref attack);
            var target=Target(__instance);
            if(target==null||__instance.hasRangeAttack())return true;
            var ai=Brain(__instance);
            if(ai==null)return Defer("ai",ref brain);
            if(!IsActor(target))return true;
            var unit=Unit(target);
            // Preserve the original fast path and every valid native recalibration.
            if(unit!=null&&unit.current_tile!=null&&Destination(__instance)!=null)return true;
            if(!__instance.hasTask()||Action(ai)?.calibrate_target_position!=true)return true;
            if(unit==null)return Defer("actor",ref actor);
            if(unit.current_tile==null)return Defer("position",ref position);
            return Defer("destination",ref destination);
        }
    }

    internal static class MarineMovementStability
    {
        sealed class Course
        {
            public int X, Y, GoalX, GoalY, HomeX, HomeY, NextSector;
            public double Next, Retry, Refresh, RestUntil, NextLook, Pace, TrafficWait, BlockedSince;
            public double SearchAfter;
            public int ExcursionStage, FailedGoals;
            public System.Random Style;
            public long ActorId;
            public object Path, Port;
            public string Owner;
            public bool HasGoal, ArmyHome;
        }
        static ConditionalWeakTable<object, Course> courses = new ConditionalWeakTable<object, Course>();
        static object worldIdentity;
        static FieldInfo worldStats, centerX, centerY, radius;
        static PropertyInfo tileX, tileY, wrappedActor;
        static MethodInfo canStep, move, followPath, isComplete, isWater, setPath;
        static PropertyInfo currentPath, pathIndex, ownerId, oceanInstance, ports;
        static FieldInfo portOwner, portX, portY, portCity;
        static MethodInfo findPath, navigationCost, findKingdom;
        static Func<int,int,bool> water;
        static MethodInfo registeredShips;
        static object occupancyWorld;
        static int occupancyFrame=-1;
        static readonly System.Collections.Generic.Dictionary<Actor,WorldTile> currentShipTiles=new System.Collections.Generic.Dictionary<Actor,WorldTile>();
        static readonly System.Collections.Generic.Dictionary<WorldTile,int> shipTileCounts=new System.Collections.Generic.Dictionary<WorldTile,int>();
        // Admit new route work proportionally to actual frame cost. The native
        // solver, water/structure predicates and travel remain unchanged.
        static object searchWorld;
        static int searchFrame = -1, frameSearches;
        static long frameSearchTicks;
        internal static long NativeRouteSearches { get; private set; }
        internal static long PatrolRouteSearches { get; private set; }
        internal static long DeferredRouteRequests { get; private set; }
        internal static long ReusedRouteRequests { get; private set; }
        internal static long GoalsReached { get; private set; }
        internal static long GoalsAccepted { get; private set; }
        internal static long ArmyHomeAssignments { get; private set; }
        internal static long TrafficDetours { get; private set; }
        internal static long TrafficYields { get; private set; }
        internal static long ObservationStops { get; private set; }
        internal static long ExcursionsStarted { get; private set; }
        internal static long ExcursionsReturned { get; private set; }
        static readonly int[] DX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        static readonly int[] DY = { 0, 1, 1, 1, 0, -1, -1, -1 };
        internal static long PatrolSteps { get; private set; }
        internal static long PatrolNoRoute { get; private set; }
        internal static long CornerDetours { get; private set; }

        internal static void Bind(Assembly ocean)
        {
            var ship = ocean.GetType("OceanBox.Entities.Ships.ShipBase", true);
            var patrol = ocean.GetType("OceanBox.Entities.Ships.Warship", true);
            worldStats = AccessTools.Field(typeof(MapBox), "map_stats");
            tileX = AccessTools.Property(ship, "TileX");
            tileY = AccessTools.Property(ship, "TileY");
            wrappedActor = AccessTools.Property(ship, "WrappedActor");
            centerX = AccessTools.Field(patrol, "_patrolCenterX");
            centerY = AccessTools.Field(patrol, "_patrolCenterY");
            radius = AccessTools.Field(patrol, "_patrolRadius");
            var ints = new[] { typeof(int), typeof(int) };
            canStep = AccessTools.DeclaredMethod(ship, "CanWaterStep", ints);
            move = AccessTools.DeclaredMethod(ship, "MoveToward", ints);
            followPath = AccessTools.DeclaredMethod(ship, "FollowPath", Type.EmptyTypes);
            isComplete = AccessTools.DeclaredMethod(ship, "IsPathComplete", Type.EmptyTypes);
            isWater = AccessTools.DeclaredMethod(ship, "IsWater", ints);
            setPath = AccessTools.DeclaredMethod(ship, "SetPathTo", ints);
            var manager = ocean.GetType("OceanBox.Core.OceanManager", true);
            var port = manager.GetNestedType("PortRecord", BindingFlags.Public | BindingFlags.NonPublic);
            var solver = ocean.GetType("OceanBox.Utils.OceanPathfinding", true);
            registeredShips=AccessTools.DeclaredMethod(manager,"GetAllShips",Type.EmptyTypes);
            var shipPosition=AccessTools.DeclaredMethod(ocean.GetType("OceanBox.Core.NativeOceanMovement",true),"SetShipPosition",new[]{typeof(Actor),typeof(WorldTile)});
            if(registeredShips==null||shipPosition==null)throw new InvalidOperationException("OceanBox occupancy contract changed.");
            currentPath = AccessTools.Property(ship, "CurrentPath");
            pathIndex = AccessTools.Property(ship, "PathIndex");
            ownerId = AccessTools.Property(ship, "KingdomId");
            oceanInstance = AccessTools.Property(manager, "Instance");
            ports = AccessTools.Property(manager, "Ports");
            portOwner = AccessTools.Field(port, "KingdomId"); portX = AccessTools.Field(port, "TileX");
            portY = AccessTools.Field(port, "TileY"); portCity = AccessTools.Field(port, "CityId");
            findKingdom = AccessTools.DeclaredMethod(manager,"FindKingdomById",new[]{typeof(string)});
            navigationCost = AccessTools.DeclaredMethod(manager,"GetNavigationCostAt",ints);
            findPath = AccessTools.DeclaredMethod(solver,"FindPath",new[]{typeof(Func<int,int,bool>),typeof(int),typeof(int),typeof(int),typeof(int),typeof(int),typeof(int),typeof(Func<int,int,float>),typeof(int),typeof(bool)});
            if (currentPath == null || pathIndex == null || ownerId == null || oceanInstance == null || ports == null ||
                portOwner == null || portX == null || portY == null || portCity == null || findKingdom == null ||
                navigationCost == null || findPath == null || isWater == null)
                throw new InvalidOperationException("OceanBox kingdom patrol contract changed.");
            water = (Func<int,int,bool>)Delegate.CreateDelegate(typeof(Func<int,int,bool>),isWater);
            var original = AccessTools.DeclaredMethod(patrol, "Patrol", Type.EmptyTypes);
            if (worldStats == null || tileX == null || tileY == null || wrappedActor == null ||
                centerX == null || centerY == null || radius == null || canStep == null || move == null ||
                followPath == null || isComplete == null || isWater == null || setPath == null ||
                original == null || original.ReturnType != typeof(void))
                throw new InvalidOperationException("OceanBox patrol contract changed.");
            var harmony = new Harmony("driftai.worldbox.oceanbox-movement-stability");
            harmony.Patch(original, prefix: new HarmonyMethod(typeof(MarineMovementStability), nameof(StablePatrol)));
            harmony.Patch(move, prefix: new HarmonyMethod(typeof(MarineMovementStability), nameof(GuardedMoveToward)));
            harmony.Patch(followPath, prefix: new HarmonyMethod(typeof(MarineMovementStability), nameof(TrafficFollow)));
            harmony.Patch(setPath,prefix:new HarmonyMethod(typeof(MarineMovementStability),nameof(StructureSafeRoute)){priority=Priority.Last});
            harmony.Patch(shipPosition,postfix:new HarmonyMethod(typeof(MarineMovementStability),nameof(ObserveShipPosition)));
            BindMarineLeaseRecovery(harmony, ocean);
            MarineWildlifeCourtesy.Bind(harmony);
        }

        // A valid lease can remain queued while the native smooth-movement batch
        // ceases calling updateMovement. Recover only that observed omission,
        // using the exact native movement routine and OceanBox safety patches.
        sealed class LeaseClock
        {
            public object World;
            public long Id;
            public Vector2 Anchor;
            public double LastNative, LastProgress, LastRecovery, LastSeen;
            public bool Recovering;
        }
        static readonly ConditionalWeakTable<Actor, LeaseClock> leaseClocks = new ConditionalWeakTable<Actor, LeaseClock>();
        [ThreadStatic] static bool recoveryCall;
        static MethodInfo nativeUpdate, activeLease;
        static PropertyInfo creatureActor;
        static FieldInfo immovable, possessed, updateDone, combinedSpeed;
        internal static long LeaseRecoverySteps { get; private set; }
        internal static long LeaseRecoveredActors { get; private set; }

        static void BindMarineLeaseRecovery(Harmony harmony, Assembly ocean)
        {
            var lease = ocean.GetType("OceanBox.Core.MarineSteeringLease", true);
            var creature = ocean.GetType("OceanBox.Entities.SeaCreatures.SeaCreatureBase", true);
            var ecology = AccessTools.DeclaredMethod(creature, "TryMarineEcology", Type.EmptyTypes);
            creatureActor = AccessTools.Property(creature, "WrappedActor");
            activeLease = AccessTools.DeclaredMethod(lease, "MovingOnLease", new[] { typeof(Actor) });
            nativeUpdate = AccessTools.DeclaredMethod(typeof(Actor), "updateMovement", new[] { typeof(float), typeof(float) });
            immovable = AccessTools.Field(typeof(Actor), "is_immovable");
            possessed = AccessTools.Field(typeof(Actor), "_possessed_movement");
            updateDone = AccessTools.Field(typeof(Actor), "_update_done");
            combinedSpeed = AccessTools.Field(typeof(Actor), "_current_combined_movement_speed");
            if (ecology == null || ecology.ReturnType != typeof(bool) || creatureActor == null || activeLease == null || nativeUpdate == null ||
                immovable == null || possessed == null || updateDone == null || combinedSpeed == null)
                throw new InvalidOperationException("Marine lease recovery contract changed.");
            harmony.Patch(nativeUpdate, postfix: new HarmonyMethod(typeof(MarineMovementStability), nameof(ObserveNativeMovement)));
            harmony.Patch(ecology, postfix: new HarmonyMethod(typeof(MarineMovementStability), nameof(CheckMarineLease)));
        }

        static bool KnownCreature(Actor a)
        {
            var id = a?.asset?.id;
            return id == "oceanbox_fish" || id == "oceanbox_shark" || id == "oceanbox_whale";
        }

        static LeaseClock LeaseState(Actor a, double now)
        {
            var world = worldStats.GetValue(World.world);
            var clock = leaseClocks.GetValue(a, _ => new LeaseClock());
            lock (clock)
            {
                if (!ReferenceEquals(world, clock.World) || clock.Id != a.getID() || now < clock.LastSeen)
                {
                    clock.World = world; clock.Id = a.getID(); clock.Anchor = a.current_position;
                    clock.LastNative = clock.LastProgress = clock.LastRecovery = now;
                    clock.Recovering = false;
                }
                clock.LastSeen = now;
            }
            return clock;
        }

        static void ObserveNativeMovement(Actor __instance)
        {
            if (recoveryCall || !KnownCreature(__instance) || !__instance.isAlive() || World.world == null) return;
            double now = World.world.getCurWorldTime();
            var clock = LeaseState(__instance, now);
            lock (clock)
            {
                clock.LastNative = now;
                clock.Recovering = false;
            }
        }

        static void CheckMarineLease(object __instance)
        {
            var a = creatureActor.GetValue(__instance) as Actor;
            if (!KnownCreature(a) || !a.isAlive() || World.world == null ||
                !(bool)activeLease.Invoke(null, new object[] { a })) return;
            RecoverUnservicedLease(a, World.world.getCurWorldTime(), true);
        }

        static void RecoverUnservicedLease(Actor __0, double __2, bool __result)
        {
            var a = __0;
            if (!__result || recoveryCall || !KnownCreature(a) || World.world == null ||
                !a.isAlive() || a.current_tile == null || Main.SimulationPaused() || !Config.game_loaded || SmoothLoader.isLoading())
                return;
            var clock = LeaseState(a, __2);
            lock (clock)
            {
                if ((a.current_position-clock.Anchor).sqrMagnitude >= .000625f)
                {
                    clock.Anchor = a.current_position;
                    clock.LastProgress = __2;
                }
                // Normal native calls always win. Never force a frozen, possessed,
                // finished, paused or route-less actor to move.
                if (__2 - clock.LastNative < .75d ||
                    (!clock.Recovering && __2 - clock.LastProgress < .75d) ||
                    __2 - clock.LastRecovery < .10d) return;
                if ((bool)immovable.GetValue(a) || (bool)possessed.GetValue(a) ||
                    (bool)updateDone.GetValue(a) || (float)combinedSpeed.GetValue(a) <= 0f ||
                    !(bool)activeLease.Invoke(null, new object[] { a })) return;
                clock.LastRecovery = __2;
            }
            var before = a.current_position;
            recoveryCall = true;
            try
            {
                // LimitMovementDelta, FrameAllowance, legal water-segment checks,
                // and the native update's own arrival handling remain authoritative.
                nativeUpdate.Invoke(a, new object[] { .1f, 0f });
            }
            finally { recoveryCall = false; }
            if ((a.current_position-before).sqrMagnitude > .000001f)
            {
                lock (clock)
                {
                    if (!clock.Recovering) LeaseRecoveredActors++;
                    clock.Recovering = true;
                    clock.LastProgress = __2;
                    clock.Anchor = a.current_position;
                }
                LeaseRecoverySteps++;
            }
        }

        static double DistanceSquared(int x, int y, int cx, int cy)
        {
            double dx = x - cx, dy = y - cy;
            return dx * dx + dy * dy;
        }

        // A diagonal direct step can be blocked by a land corner even when one
        // of its orthogonal components is legal. Preserve the original goal
        // owner; change only this one local native step.
        static void AllowOrthogonalStep(object __instance, ref int __0, ref int __1)
        {
            if (World.world == null || !Config.game_loaded || SmoothLoader.isLoading()) return;
            int x = (int)tileX.GetValue(__instance), y = (int)tileY.GetValue(__instance);
            int dx = Math.Sign(__0 - x), dy = Math.Sign(__1 - y);
            if (dx == 0 || dy == 0 || (bool)canStep.Invoke(__instance, new object[] { x + dx, y + dy })) return;
            bool horizontal = (bool)canStep.Invoke(__instance, new object[] { x + dx, y });
            bool vertical = (bool)canStep.Invoke(__instance, new object[] { x, y + dy });
            if (!horizontal && !vertical) return;
            if (horizontal && (!vertical || Math.Abs(__0 - x) >= Math.Abs(__1 - y)))
            { __0 = x + dx; __1 = y; }
            else { __0 = x; __1 = y + dy; }
            CornerDetours++;
        }

        static bool Complete(object ship) => (bool)isComplete.Invoke(ship, null);

        static bool IsWarship(object ship) => (wrappedActor.GetValue(ship) as Actor)?.asset?.id=="oceanbox_warship";
        static WorldTile Tile(int x,int y) => x>=0 && y>=0 && x<MapBox.width && y<MapBox.height ? World.world.GetTile(x,y) : null;
        static bool ClearWater(int x,int y)
        {
            if(!water(x,y))return false;
            var t=Tile(x,y);
            return t!=null && !t.hasBuilding();
        }
        static bool ClearLeg(int x,int y,int nx,int ny)
        {
            int dx=nx-x,dy=ny-y;
            return Math.Abs(dx)<=1 && Math.Abs(dy)<=1 && (dx!=0||dy!=0) && ClearWater(nx,ny) &&
                (dx==0||dy==0||(ClearWater(x+dx,y)&&ClearWater(x,y+dy)));
        }
        // Native setCurrentTilePosition changes the actor's current_tile immediately,
        // while the native tile unit list is rebuilt later. Derive one frame-local
        // occupancy view from OceanBox's existing authoritative ship list and refresh
        // changed entries at its actual position callback, never persist a fleet registry.
        static void CountTile(WorldTile t,int delta)
        {
            if(t==null)return;int count;shipTileCounts.TryGetValue(t,out count);count+=delta;
            if(count<=0)shipTileCounts.Remove(t);else shipTileCounts[t]=count;
        }
        static void RefreshOccupancy()
        {
            var identity=worldStats.GetValue(World.world);int frame=Time.frameCount;
            if(ReferenceEquals(identity,occupancyWorld)&&frame==occupancyFrame)return;
            occupancyWorld=identity;occupancyFrame=frame;currentShipTiles.Clear();shipTileCounts.Clear();
            var m=oceanInstance.GetValue(null);if(m==null)return;
            var list=registeredShips.Invoke(m,null) as IEnumerable;if(list==null)return;
            foreach(object ship in list)
            {
                var a=wrappedActor.GetValue(ship) as Actor;
                if(a==null||!a.isAlive()||a.current_tile==null||currentShipTiles.ContainsKey(a))continue;
                currentShipTiles[a]=a.current_tile;CountTile(a.current_tile,1);
            }
        }
        static void ObserveShipPosition(Actor __0)
        {
            if(__0==null||World.world==null||Time.frameCount!=occupancyFrame||!ReferenceEquals(occupancyWorld,worldStats.GetValue(World.world)))return;
            WorldTile old;if(!currentShipTiles.TryGetValue(__0,out old)||ReferenceEquals(old,__0.current_tile))return;
            CountTile(old,-1);currentShipTiles[__0]=__0.current_tile;CountTile(__0.current_tile,1);
        }
        static int BoatsAt(Actor self,int x,int y)
        {
            var t=Tile(x,y);if(t==null)return 0;
            RefreshOccupancy();int count;shipTileCounts.TryGetValue(t,out count);
            WorldTile own;if(self!=null&&currentShipTiles.TryGetValue(self,out own)&&ReferenceEquals(t,own))count--;
            if(t.hasUnits())t.doUnits((Action<Actor>)(a=>{
                if(a!=null&&!ReferenceEquals(a,self)&&a.isAlive()&&ReferenceEquals(a.current_tile,t)&&a.asset!=null&&a.asset.is_boat&&!currentShipTiles.ContainsKey(a))count++;
            }));
            return Math.Max(0,count);
        }
        static int NearbyBoats(Actor self,int x,int y)
        {
            int count=0;for(int i=0;i<8;i++)count+=BoatsAt(self,x+DX[i],y+DY[i]);return count;
        }
        static bool FreeLeg(object ship,Actor actor,int x,int y,int nx,int ny)
        {
            return ClearLeg(x,y,nx,ny) && BoatsAt(actor,nx,ny)==0 &&
                (bool)canStep.Invoke(ship,new object[]{nx,ny});
        }
        static Course CourseFor(object ship,Actor actor,int x,int y,double now)
        {
            var identity=worldStats.GetValue(World.world);
            if(!ReferenceEquals(worldIdentity,identity))
            {courses=new ConditionalWeakTable<object,Course>();worldIdentity=identity;}
            Course state;
            long id=actor.getID();
            if(!courses.TryGetValue(ship,out state) || state.ActorId!=id || now<state.Next-10d)
            {
                courses.Remove(ship);
                var rng=new System.Random(unchecked((int)(id^(id>>32))*16777619));
                state=new Course{X=x,Y=y,ActorId=id,NextSector=rng.Next(8),Next=now+rng.NextDouble()*.3,Refresh=now,
                    Style=rng,Pace=.17d+rng.NextDouble()*.23d,NextLook=now+5d+rng.NextDouble()*11d,BlockedSince=-1d};
                courses.Add(ship,state);
            }
            return state;
        }
        // Native per-tile occupancy, not a second global fleet index. Prefer a local
        // free step, with native water and corner checks still authoritative.
        static bool GuardedMoveToward(object __instance,ref int __0,ref int __1)
        {
            AllowOrthogonalStep(__instance,ref __0,ref __1);
            if(World.world==null || !Config.game_loaded || SmoothLoader.isLoading() || !IsWarship(__instance))return true;
            if(Main.SimulationPaused())return false;
            int x=(int)tileX.GetValue(__instance),y=(int)tileY.GetValue(__instance);
            var actor=wrappedActor.GetValue(__instance) as Actor;
            double now=World.world.getCurWorldTime();var clock=CourseFor(__instance,actor,x,y,now);
            if(now<clock.TrafficWait)return false;
            int nx=x+Math.Sign(__0-x),ny=y+Math.Sign(__1-y);
            if(nx==x&&ny==y)return false;
            bool direct=FreeLeg(__instance,actor,x,y,nx,ny);
            if(direct && NearbyBoats(actor,nx,ny)==0)return true;
            double oldDistance=DistanceSquared(x,y,__0,__1);
            double best=double.MaxValue;int ax=x,ay=y;
            for(int i=0;i<8;i++)
            {
                int tx=x+DX[i],ty=y+DY[i];
                if(!FreeLeg(__instance,actor,x,y,tx,ty))continue;
                double distance=DistanceSquared(tx,ty,__0,__1);
                if(distance>oldDistance+2d)continue;
                double score=distance+3d*NearbyBoats(actor,tx,ty);
                if(score<best){best=score;ax=tx;ay=ty;}
            }
            if(ax==x&&ay==y){clock.TrafficWait=now+.35d+clock.Style.NextDouble()*.35d;TrafficYields++;return false;}
            if(direct && best>=DistanceSquared(nx,ny,__0,__1)+3d*NearbyBoats(actor,nx,ny))return true;
            if(ax!=nx||ay!=ny)TrafficDetours++;
            __0=ax;__1=ay;return true;
        }
        static bool MaySearch(Course state)
        {
            var identity=worldStats.GetValue(World.world);int frame=Time.frameCount;
            if(!ReferenceEquals(identity,searchWorld)||frame!=searchFrame)
            {searchWorld=identity;searchFrame=frame;frameSearches=0;frameSearchTicks=0;}
            double now=Time.realtimeSinceStartup;
            if(now<state.SearchAfter || frameSearches>=2 ||
               frameSearchTicks>=System.Diagnostics.Stopwatch.Frequency*0.004d)
            {DeferredRouteRequests++;return false;}
            return true;
        }
        static IList Search(Course state,Func<int,int,bool> pass,int x,int y,int gx,int gy,
                            Func<int,int,float> cost,int limit,bool patrol)
        {
            long start=System.Diagnostics.Stopwatch.GetTimestamp();frameSearches++;
            if(patrol)PatrolRouteSearches++;else NativeRouteSearches++;
            IList path=null;
            try
            {
                path=findPath.Invoke(null,new object[]{pass,MapBox.width,MapBox.height,x,y,gx,gy,cost,limit,true}) as IList;
                return path;
            }
            finally
            {
                frameSearchTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;
                // A moving origin or changing request is not a reason to spin
                // the full solver on every scheduler callback. Retry fairly;
                // native direct-step fallback still follows the existing guards.
                state.SearchAfter=Time.realtimeSinceStartup+(path!=null&&path.Count>0?.35d:1.25d);
            }
        }
        static bool SameUsableRoute(object ship,int x,int y,int gx,int gy)
        {
            var path=currentPath.GetValue(ship) as IList;
            int i=(int)pathIndex.GetValue(ship);
            if(path==null||i<0||i>=path.Count)return false;
            var last=(ValueTuple<int,int>)path[path.Count-1];
            if(last.Item1!=gx||last.Item2!=gy||!ClearWater(gx,gy))return false;
            var next=(ValueTuple<int,int>)path[i];
            if(next.Item1==x&&next.Item2==y&&i+1<path.Count)next=(ValueTuple<int,int>)path[i+1];
            return (next.Item1==x&&next.Item2==y)||ClearLeg(x,y,next.Item1,next.Item2);
        }
        static bool StructureSafeRoute(object __instance,int __0,int __1)
        {
            if(World.world==null || !Config.game_loaded || SmoothLoader.isLoading() || !IsWarship(__instance))return true;
            var manager=oceanInstance.GetValue(null);if(manager==null)return true;
            int x=(int)tileX.GetValue(__instance),y=(int)tileY.GetValue(__instance);
            if(SameUsableRoute(__instance,x,y,__0,__1)){ReusedRouteRequests++;return false;}
            var actor=wrappedActor.GetValue(__instance) as Actor;
            if(actor==null||!actor.isAlive())return true;
            var state=CourseFor(__instance,actor,x,y,World.world.getCurWorldTime());
            if(!MaySearch(state))
            {
                // Do not follow an obsolete destination when a new request
                // has to wait. Existing guarded local movement remains usable.
                currentPath.SetValue(__instance,null);pathIndex.SetValue(__instance,0);return false;
            }
            var cost=(Func<int,int,float>)Delegate.CreateDelegate(typeof(Func<int,int,float>),manager,navigationCost);
            var path=Search(state,ClearWater,x,y,__0,__1,cost,10000,false);
            currentPath.SetValue(__instance,path);pathIndex.SetValue(__instance,0);
            return false;
        }
        // A blocked next path cell is transient, not a failed global route. Rejoin
        // a nearby later path cell through a legal native step, otherwise yield.
        static bool TrafficFollow(object __instance,ref bool __result)
        {
            if(World.world==null || !Config.game_loaded || SmoothLoader.isLoading() || !IsWarship(__instance))return true;
            if(Main.SimulationPaused()){__result=true;return false;}
            var actor=wrappedActor.GetValue(__instance) as Actor;
            var path=currentPath.GetValue(__instance) as IList;
            int i=(int)pathIndex.GetValue(__instance);
            if(path==null||i<0||i>=path.Count)return true;
            int x=(int)tileX.GetValue(__instance),y=(int)tileY.GetValue(__instance);
            var next=(ValueTuple<int,int>)path[i];
            // Native route can begin on its existing tile; allow native index advance.
            if(next.Item1==x&&next.Item2==y)return true;
            double now=World.world.getCurWorldTime();var state=CourseFor(__instance,actor,x,y,now);
            if(now<state.TrafficWait){__result=true;return false;}
            bool free=FreeLeg(__instance,actor,x,y,next.Item1,next.Item2);
            int crowd=free?NearbyBoats(actor,next.Item1,next.Item2):int.MaxValue;
            if(free && crowd==0){state.BlockedSince=-1d;return true;}
            int ax=x,ay=y,join=-1;double best=double.MaxValue;
            for(int k=0;k<8;k++)
            {
                int tx=x+DX[k],ty=y+DY[k];
                if(!FreeLeg(__instance,actor,x,y,tx,ty))continue;
                int nearby=NearbyBoats(actor,tx,ty);
                if(free && nearby>=crowd)continue;
                for(int j=i+1;j<Math.Min(path.Count,i+4);j++)
                {
                    var later=(ValueTuple<int,int>)path[j];
                    bool here=tx==later.Item1&&ty==later.Item2;
                    if(!here && !ClearLeg(tx,ty,later.Item1,later.Item2))continue;
                    if(BoatsAt(actor,later.Item1,later.Item2)>0)continue;
                    double score=nearby*4d+DistanceSquared(tx,ty,next.Item1,next.Item2)+(j-i)*.2;
                    if(score<best){best=score;ax=tx;ay=ty;join=here?j+1:j;}
                }
            }
            if(join>=0)
            {
                move.Invoke(__instance,new object[]{ax,ay});
                if((int)tileX.GetValue(__instance)==ax && (int)tileY.GetValue(__instance)==ay)
                {pathIndex.SetValue(__instance,join);state.BlockedSince=-1d;TrafficDetours++;__result=join<path.Count;return false;}
                if((int)tileX.GetValue(__instance)!=x || (int)tileY.GetValue(__instance)!=y){__result=true;return false;}
            }
            if(free){state.BlockedSince=-1d;return true;}
            if(state.BlockedSince<0)state.BlockedSince=now;
            state.TrafficWait=now+.35d+state.Style.NextDouble()*.35d;TrafficYields++;
            if(now-state.BlockedSince>2.5d)
            {
                // Clear this native path once so its original owner can select again.
                currentPath.SetValue(__instance,null);pathIndex.SetValue(__instance,0);state.BlockedSince=-1d;
                __result=false;return false;
            }
            __result=true;return false;
        }

        // Use the existing port and kingdom registries, not an independent fleet owner.
        // Patrol-only: native escort/repair/other assigned states still own their routes.
        const int HomeRadius = 28;
        static void ForgetRoute(object ship, Course state)
        {
            if (state.Path != null && ReferenceEquals(currentPath.GetValue(ship),state.Path))
            { currentPath.SetValue(ship,null); pathIndex.SetValue(ship,0); }
            state.Path = null; state.HasGoal = false;
        }
        static void RefreshHome(object ship, Course state, object manager, int x, int y, double now)
        {
            string owner = (string)ownerId.GetValue(ship);
            if (now < state.Refresh && owner == state.Owner) return;
            state.Refresh = now + 8d;
            object nearest = null, armyPort = null, retainedPort = null;
            double best = double.MaxValue, armyDistance = double.MaxValue;
            var kingdom = string.IsNullOrEmpty(owner) ? null : findKingdom.Invoke(manager,new object[]{owner}) as Kingdom;
            // Army association is a coastal rendezvous preference, never an alternate
            // combat or land-unit control system. Only living same-kingdom captains count.
            var armyCities = new System.Collections.Generic.Dictionary<long,WorldTile>();
            if (kingdom != null)
                foreach(var city in kingdom.getCities())
                {
                    if (city == null || !city.isInDanger()) continue;
                    var captain = city.getArmy()?.getCaptain();
                    if (captain != null && captain.isAlive() && ReferenceEquals(captain.kingdom,kingdom) && captain.current_tile != null)
                        armyCities[city.data.id]=captain.current_tile;
                }
            foreach(object port in (IEnumerable)ports.GetValue(manager))
            {
                if (port == null || string.IsNullOrEmpty(owner) || (string)portOwner.GetValue(port) != owner) continue;
                int px=(int)portX.GetValue(port), py=(int)portY.GetValue(port);
                double dist=DistanceSquared(x,y,px,py);
                if(dist<best) {best=dist;nearest=port;}
                if(state.Owner==owner && state.Port!=null && (long)portCity.GetValue(state.Port)==(long)portCity.GetValue(port))retainedPort=port;
                WorldTile captainTile;
                if(armyCities.TryGetValue((long)portCity.GetValue(port),out captainTile) &&
                   DistanceSquared(captainTile.x,captainTile.y,px,py)<=20d*20d && dist<armyDistance && dist<=64d*64d)
                {armyDistance=dist;armyPort=port;}
            }
            object chosen=armyPort??retainedPort??nearest;
            int hx=chosen==null?(int)centerX.GetValue(ship):(int)portX.GetValue(chosen);
            int hy=chosen==null?(int)centerY.GetValue(ship):(int)portY.GetValue(chosen);
            if(state.Owner!=owner || hx!=state.HomeX || hy!=state.HomeY || state.ArmyHome!=(armyPort!=null))
            {
                ForgetRoute(ship,state); state.HomeX=hx; state.HomeY=hy;state.ExcursionStage=0;state.FailedGoals=0;
                if(armyPort!=null) ArmyHomeAssignments++;
            }
            state.Port=chosen; state.Owner=owner; state.ArmyHome=armyPort!=null;
        }
        const int OuterRadius=56;
        static bool StablePatrol(object __instance)
        {
            var world=World.world;
            if(world==null || !Config.game_loaded || SmoothLoader.isLoading()) return true;
            if(Main.SimulationPaused())return false;
            var actor=wrappedActor.GetValue(__instance) as Actor;
            if(actor==null || !actor.isAlive())return true;
            var manager=oceanInstance.GetValue(null);
            if(manager==null)return false;
            int x=(int)tileX.GetValue(__instance), y=(int)tileY.GetValue(__instance);
            double now=world.getCurWorldTime();var state=CourseFor(__instance,actor,x,y,now);
            if(now<state.Next)return false;
            state.Next=now+state.Pace*(.9d+state.Style.NextDouble()*.2d);
            if(state.X!=x || state.Y!=y){ForgetRoute(__instance,state);state.X=x;state.Y=y;}
            RefreshHome(__instance,state,manager,x,y,now);
            if(now<state.RestUntil)return false;
            if(now>=state.NextLook && !state.ArmyHome && BoatsAt(actor,x,y)==0)
            {
                state.RestUntil=now+.8d+state.Style.NextDouble()*2d;
                state.NextLook=now+7d+state.Style.NextDouble()*15d;
                ObservationStops++;return false;
            }
            if(state.HasGoal && ReferenceEquals(currentPath.GetValue(__instance),state.Path))
            {
                if(!Complete(__instance))
                {
                    followPath.Invoke(__instance,null);
                    int nx=(int)tileX.GetValue(__instance),ny=(int)tileY.GetValue(__instance);
                    if(nx!=x||ny!=y)PatrolSteps++;
                    state.X=nx;state.Y=ny;
                    if(nx==state.GoalX&&ny==state.GoalY)
                    {
                        GoalsReached++;ForgetRoute(__instance,state);state.FailedGoals=0;
                        if(state.ExcursionStage==1)state.ExcursionStage=2;
                        else if(state.ExcursionStage==2)state.ExcursionStage=3;
                        else if(state.ExcursionStage==3){state.ExcursionStage=0;ExcursionsReturned++;}
                        state.Retry=now+.4d+state.Style.NextDouble()*2d;
                    }
                    else if(Complete(__instance)){ForgetRoute(__instance,state);state.Retry=now+2d+state.Style.NextDouble()*2d;}
                    return false;
                }
                ForgetRoute(__instance,state);
            }
            if(now<state.Retry||!MaySearch(state))return false;
            state.Retry=now+2.5d+state.Style.NextDouble()*2d;
            int homeX=state.HomeX,homeY=state.HomeY;
            if(state.ArmyHome)state.ExcursionStage=0;
            double distHome=DistanceSquared(x,y,homeX,homeY);
            if(state.ExcursionStage==0 && !state.ArmyHome && distHome<=HomeRadius*HomeRadius && state.Style.NextDouble()<.19d)
            {state.ExcursionStage=1;}
            bool outer=state.ExcursionStage==1||state.ExcursionStage==2;
            bool returning=state.ExcursionStage==3||(!outer&&distHome>HomeRadius*HomeRadius);
            int gx=0,gy=0;bool goal=false;
            if(returning && distHome>OuterRadius*OuterRadius)
            {
                double len=Math.Sqrt(distHome);int step=Math.Min(18,(int)len);
                gx=x+(int)Math.Round((homeX-x)*step/len);gy=y+(int)Math.Round((homeY-y)*step/len);
                goal=ClearWater(gx,gy)&&BoatsAt(actor,gx,gy)==0;
            }
            if(!goal)
            {
                for(int i=0;i<16;i++)
                {
                    int sector=(state.NextSector+i)%8;
                    int range=outer?(i<8?state.Style.Next(30,43):state.Style.Next(26,32)):(i<8?state.Style.Next(10,21):state.Style.Next(7,12));
                    double norm=DX[sector]!=0&&DY[sector]!=0?.70710678d:1d;
                    int tx=homeX+(int)Math.Round(DX[sector]*range*norm)+state.Style.Next(-3,4);
                    int ty=homeY+(int)Math.Round(DY[sector]*range*norm)+state.Style.Next(-3,4);
                    if(DistanceSquared(tx,ty,x,y)<49||(tx==state.GoalX&&ty==state.GoalY)||!ClearWater(tx,ty)||BoatsAt(actor,tx,ty)>0)continue;
                    if(DistanceSquared(tx,ty,homeX,homeY)>(outer?OuterRadius*OuterRadius:HomeRadius*HomeRadius))continue;
                    gx=tx;gy=ty;goal=true;state.NextSector=(sector+state.Style.Next(2,7))%8;break;
                }
            }
            if(!goal){if(++state.FailedGoals>=3){state.ExcursionStage=0;state.FailedGoals=0;}PatrolNoRoute++;return false;}
            state.GoalX=gx;state.GoalY=gy;
            int limit=outer||returning?OuterRadius:HomeRadius;
            double allowed=Math.Max((double)limit*limit,distHome);
            Func<int,int,bool> permitted=(tx,ty)=>ClearWater(tx,ty)&&DistanceSquared(tx,ty,homeX,homeY)<=allowed;
            var nativeCost=(Func<int,int,float>)Delegate.CreateDelegate(typeof(Func<int,int,float>),manager,navigationCost);
            // Tiny deterministic route preference makes equal alternatives differ by
            // vessel without adding another solver or scanning entities in A*.
            Func<int,int,float> cost=(tx,ty)=>nativeCost(tx,ty)+((uint)unchecked(tx*73856093^ty*19349663^(int)state.ActorId)%11)*.015f;
            var path=Search(state,permitted,x,y,gx,gy,cost,outer||returning?1100:512,true);
            if(path==null||path.Count==0){if(++state.FailedGoals>=3){state.ExcursionStage=0;state.FailedGoals=0;}PatrolNoRoute++;return false;}
            currentPath.SetValue(__instance,path);pathIndex.SetValue(__instance,0);state.Path=path;state.HasGoal=true;
            GoalsAccepted++;if(state.ExcursionStage==1)ExcursionsStarted++;return false;
        }

    }
    internal static class MarineWildlifeCourtesy
    {
        static FieldInfo attackedBy, attackTarget;
        internal static void Bind(Harmony harmony)
        {
            attackedBy=AccessTools.Field(typeof(Actor),"attackedBy"); attackTarget=AccessTools.Field(typeof(Actor),"attack_target");
            var eligibility=AccessTools.DeclaredMethod(typeof(BaseSimObject),"canAttackTarget",new[]{typeof(BaseSimObject),typeof(bool),typeof(bool)});
            var assign=AccessTools.DeclaredMethod(typeof(Actor),"setAttackTarget",new[]{typeof(BaseSimObject)});
            var perform=AccessTools.DeclaredMethod(typeof(Actor),"tryToAttack",new[]{typeof(BaseSimObject),typeof(bool),typeof(Action),typeof(Vector3),typeof(Kingdom),typeof(WorldTile),typeof(float)});
            var keep=AccessTools.DeclaredMethod(typeof(Actor),"shouldContinueToAttackTarget",Type.EmptyTypes);
            if(attackedBy==null || attackTarget==null || eligibility==null || assign==null || perform==null || keep==null)
                throw new InvalidOperationException("Marine wildlife courtesy contract changed.");
            harmony.Patch(eligibility,prefix:new HarmonyMethod(typeof(MarineWildlifeCourtesy),nameof(Eligibility)));
            harmony.Patch(assign,prefix:new HarmonyMethod(typeof(MarineWildlifeCourtesy),nameof(Assign)));
            harmony.Patch(perform,prefix:new HarmonyMethod(typeof(MarineWildlifeCourtesy),nameof(Perform)));
            harmony.Patch(keep,prefix:new HarmonyMethod(typeof(MarineWildlifeCourtesy),nameof(Keep)));
        }
        static bool Forbidden(BaseSimObject source, BaseSimObject target)
        {
            var ship=source as Actor;var creature=target as Actor;
            string sid=ship?.asset?.id,tid=creature?.asset?.id;
            if(tid!="oceanbox_fish" && tid!="oceanbox_whale")return false;
            if(sid!="oceanbox_fishing_boat" && sid!="oceanbox_trade_ship" && sid!="oceanbox_warship" && sid!="oceanbox_pirate_ship")return false;
            // Native Actor.getHit owns this evidence and clears it on death/disposal.
            // No artificial aggression, no override of a native negative result.
            return !ReferenceEquals(attackedBy.GetValue(ship),creature);
        }
        static bool Eligibility(BaseSimObject __instance,BaseSimObject __0,ref bool __result)
        {if(!Forbidden(__instance,__0))return true;__result=false;return false;}
        static bool Assign(Actor __instance,BaseSimObject __0)=>!Forbidden(__instance,__0);
        static bool Perform(Actor __instance,BaseSimObject __0,ref bool __result)
        {if(!Forbidden(__instance,__0))return true;__result=false;return false;}
        static bool Keep(Actor __instance,ref bool __result)
        {if(!Forbidden(__instance,attackTarget.GetValue(__instance) as BaseSimObject))return true;__result=false;return false;}
    }

}

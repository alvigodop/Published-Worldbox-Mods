using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DivineDynasties.CivilianResponse {
    // Detached candidate until CivilianResponse owns registration and isolated qualification.
    internal static class NativePostwarRecovery {
        const int CityLimit=128;
        const double MaxAge=120.0, RetryAfter=5.0;
        static MapBox epochWorld;
        static object epochMap;
        static double latest;
        static readonly Dictionary<long, CityRecovery> Cities=new Dictionary<long, CityRecovery>();
        [ThreadStatic] static Strike active;

        sealed class CityRecovery {
            internal City City;
            internal object CityData;
            internal Kingdom Realm;
            internal readonly PostwarRecoveryPreference Policy=new PostwarRecoveryPreference();
            internal readonly Dictionary<long, Loss> Losses=new Dictionary<long, Loss>();
            internal long Selected;
        }
        sealed class Loss {
            internal War War;
            internal object WarData;
            internal long WarId;
            internal Kingdom Enemy;
            internal WorldTile Tile;
            internal string Asset;
            internal double At, After;
            internal bool Peace;
            internal Building Replacement;
            internal object ReplacementData;
            internal long ReplacementId;
        }
        sealed class Strike {
            internal Strike Prior;
            internal MapBox World;
            internal object Map, Data;
            internal Building Building;
            internal City City;
            internal Kingdom Realm, Enemy;
            internal War War;
            internal object WarData;
            internal long WarId;
            internal WorldTile Tile;
            internal string Asset;
            internal long Id;
            internal bool Lethal;
        }
        static bool ReadEpoch(out MapBox w,out double now) {
            w=World.world;
            now=w==null?Double.NaN:w.getCurWorldTime();
            if(w==null || w.map_stats==null || Double.IsNaN(now) || Double.IsInfinity(now)) return false;
            if(!ReferenceEquals(epochWorld,w) || !ReferenceEquals(epochMap,w.map_stats) || now<latest) {
                Cities.Clear();
                epochWorld=w;
                epochMap=w.map_stats;
            }
            latest=now;
            return true;
        }
        static bool KnownCity(MapBox w,City city) => city?.data!=null && city.getID()>0 &&
            ReferenceEquals(w.cities.get(city.getID()),city);
        static War OpposedWar(MapBox w,Kingdom realm,Kingdom enemy) {
            War found=null;
            foreach(var war in w.wars.getActiveWars()) {
                if(war?.data==null || war.hasEnded() || !war.isInWarWith(realm,enemy)) continue;
                if(found!=null) return null;
                found=war;
            }
            return found;
        }
        static bool AnyWar(MapBox w,Kingdom realm) {
            foreach(var war in w.wars.getActiveWars())
                if(war?.data!=null && !war.hasEnded() && war.hasKingdom(realm)) return true;
            return false;
        }
        static bool Same(CityRecovery c,City city) => ReferenceEquals(c.City,city) &&
            ReferenceEquals(c.CityData,city.data) && ReferenceEquals(c.Realm,city.kingdom);
        static void BeforeHit(Building __instance,BaseSimObject __3,out Strike __state) {
            var frame=new Strike { Prior=active };
            __state=frame;
            active=frame; // A nested, unqualified hit cannot borrow attribution.
            if(observerFault) return; // Finalizer still balances the hit scope.
            try { CaptureStrike(__instance,__3,frame); }
            catch (Exception) { frame.Building=null; DisablePreference(); }
        }
        static void CaptureStrike(Building __instance,BaseSimObject __3,Strike frame) {
            if(!ReadEpoch(out var w,out _) || !(__3 is Actor attacker) || attacker.data==null ||
                !attacker.isAlive() || attacker.getID()<=0 || !ReferenceEquals(w.units.get(attacker.getID()),attacker) ||
                __instance?.data==null || __instance.getID()<=0 ||
                !ReferenceEquals(w.buildings.get(__instance.getID()),__instance) || __instance.isRuin() ||
                __instance.isOnRemove() || __instance.isUnderConstruction() || __instance.getHealth()<=0) return;
            var city=__instance.getCity();
            var enemy=attacker.kingdom;
            var tile=__instance.current_tile;
            var asset=__instance.asset?.id;
            if(!KnownCity(w,city) || city.kingdom?.data==null || enemy?.data==null || ReferenceEquals(city.kingdom,enemy) ||
                String.IsNullOrEmpty(asset) || tile?.zone?.city!=city || !ReferenceEquals(tile.building,__instance)) return;
            var war=OpposedWar(w,city.kingdom,enemy);
            if(war==null || war.getID()<=0) return;
            frame.World=w; frame.Map=w.map_stats; frame.Data=__instance.data; frame.Building=__instance;
            frame.City=city; frame.Realm=city.kingdom; frame.Enemy=enemy; frame.Tile=tile;
            frame.War=war; frame.WarData=war.data; frame.WarId=war.getID(); frame.Asset=asset; frame.Id=__instance.getID();
        }
        static void BeforeRuins(Building __instance) {
            if(observerFault) return;
            try { BeforeRuinsCore(__instance); }
            catch (Exception) { DisablePreference(); }
        }
        static void BeforeRuinsCore(Building __instance) {
            var a=active;
            if(a?.Building!=null && ReferenceEquals(a.Building,__instance) &&
                ReferenceEquals(a.Data,__instance.data) && __instance.getHealth()==0) a.Lethal=true;
        }
        static void AfterHit(Building __instance,Strike __state,bool __runOriginal) {
            if(observerFault) return;
            try { AfterHitCore(__instance,__state,__runOriginal); }
            catch (Exception) { DisablePreference(); }
        }
        static void AfterHitCore(Building __instance,Strike __state,bool __runOriginal) {
            var a=__state;
            if(!__runOriginal || a==null || !a.Lethal || !ReferenceEquals(active,a) ||
                !ReadEpoch(out var w,out var now) || !ReferenceEquals(w,a.World) || !ReferenceEquals(w.map_stats,a.Map) ||
                !ReferenceEquals(a.Building,__instance) || !ReferenceEquals(a.Data,__instance.data) ||
                !(__instance.isRuin() || __instance.isOnRemove()) || !KnownCity(w,a.City) ||
                !ReferenceEquals(a.City.kingdom,a.Realm) || (!ReferenceEquals(OpposedWar(w,a.Realm,a.Enemy),a.War) || !ReferenceEquals(a.War.data,a.WarData))) return;
            long key=a.City.getID();
            if(Cities.TryGetValue(key,out var c) && !Same(c,a.City)) {Cities.Remove(key); c=null;}
            if(c==null) {
                if(Cities.Count>=CityLimit) Sweep(w,now);
                if(Cities.Count>=CityLimit) return;
                c=new CityRecovery{City=a.City,CityData=a.City.data,Realm=a.Realm};
                Cities.Add(key,c);
            }
            if(c.Policy.Observe(a.Id,a.WarId,a.Asset,now))
                c.Losses.Add(a.Id,new Loss{War=a.War,WarId=a.WarId,WarData=a.WarData,Enemy=a.Enemy,Tile=a.Tile,Asset=a.Asset,At=now});
        }
        static Exception FinishHit(Strike __state,Exception __exception) {
            if(ReferenceEquals(active,__state)) active=__state?.Prior;
            return __exception;
        }
        static void AfterWar(War __0,bool __runOriginal) {
            if(observerFault) return;
            try { AfterWarCore(__0,__runOriginal); }
            catch (Exception) { DisablePreference(); }
        }
        static void AfterWarCore(War __0,bool __runOriginal) {
            if(!__runOriginal || __0==null || !__0.hasEnded() || !ReadEpoch(out var w,out var now)) return;
            Sweep(w,now);
            foreach(var c in Cities.Values)
                foreach(var l in c.Losses.Values)
                    if(ReferenceEquals(l.War,__0) && ReferenceEquals(l.WarData,__0.data) && l.WarId==__0.getID()) l.Peace=true;
        }
        static void Sweep(MapBox w,double now) {
            var remove=new List<long>();
            foreach(var pair in Cities) {
                var c=pair.Value;
                if(!KnownCity(w,c.City) || !Same(c,c.City)) {remove.Add(pair.Key);continue;}
                Prune(c,now);
                if(c.Losses.Count==0) remove.Add(pair.Key);
            }
            foreach(long id in remove) Cities.Remove(id);
        }
        static void Prune(CityRecovery c,double now) {
            c.Policy.Expire(now,MaxAge);
            var expired=new List<long>();
            foreach(var row in c.Losses)
                if(now<row.Value.At || now-row.Value.At>MaxAge) expired.Add(row.Key);
            foreach(long id in expired) c.Losses.Remove(id);
        }
        static BuildOrder Prefer(City city,IList<BuildOrder> eligible) {
            if(!ReadEpoch(out var w,out var now) || !KnownCity(w,city) ||
                !Cities.TryGetValue(city.getID(),out var c) || !Same(c,city) || AnyWar(w,c.Realm)) return null;
            Prune(c,now);
            foreach(var l in c.Losses.Values) if(l.Replacement!=null) return null;
            c.Selected=0;
            bool ok=c.Policy.TryPreferred(eligible,
                order=>order==null || order.upgrade ? null : order.getBuildingAsset(city)?.id,
                war=>{foreach(var l in c.Losses.Values) if(l.WarId==war && !l.Peace) return false; return true;},
                id=>c.Losses.TryGetValue(id,out var l) && l.Peace && now>=l.After && l.Tile?.zone?.city==city && l.Tile.building==null,
                now,MaxAge,out var choice,out var loss);
            if(!ok) return null;
            c.Selected=loss;
            c.Losses[loss].After=now+RetryAfter;
            return choice;
        }
        static void AfterBuild(City __0,bool __runOriginal) {
            if(observerFault) return;
            try { AfterBuildCore(__0,__runOriginal); }
            catch (Exception) { DisablePreference(); }
        }
        static void AfterBuildCore(City __0,bool __runOriginal) {
            if(!__runOriginal || !ReadEpoch(out var w,out var now) || !KnownCity(w,__0) ||
                !Cities.TryGetValue(__0.getID(),out var c) || !Same(c,__0)) return;
            Prune(c,now);
            long selected=c.Selected;
            c.Selected=0;
            var project=__0.under_construction_building;
            if(selected>0 && c.Losses.TryGetValue(selected,out var l) && project?.data!=null &&
                project.getID()>0 && project.getID()!=selected && project.asset?.id==l.Asset &&
                ReferenceEquals(project.getCity(),__0)) {
                l.Replacement=project; l.ReplacementData=project.data; l.ReplacementId=project.getID();
            }
            long completed=0;
            foreach(var row in c.Losses) {
                var b=row.Value.Replacement;
                if(b==null) continue;
                if(b.isRuin() || b.isOnRemove() || !ReferenceEquals(b.data,row.Value.ReplacementData) ||
                    !ReferenceEquals(b.getCity(),__0) || b.getID()!=row.Value.ReplacementId) {
                    row.Value.Replacement=null; continue;
                }
                if(!b.isUnderConstruction() && ReferenceEquals(w.buildings.get(b.getID()),b) &&
                    c.Policy.AcknowledgeCompleted(row.Key,b.getID(),b.asset?.id)) {completed=row.Key;break;}
            }
            if(completed>0) c.Losses.Remove(completed);
        }
        static void DisablePreference() {
            observerFault=true;
            NativePostwarBuildChoice.SelectPreferred=null;
        }
        static bool observerFault;
        internal static string BindingStatus { get; private set; } = "not attempted";
        // The reviewed Frontiers prefix may take the whole tick; in that case
        // the copied native body (and our selector) never runs. The reviewed
        // Walls postfix retains its own separate fortification handling.
        internal static bool KnownBuildTickPeers(Patches peers)
        {
            if (peers==null) return true;
            if (peers.Transpilers.Count!=0 || peers.Finalizers.Count!=0 ||
                peers.Prefixes.Count>1 || peers.Postfixes.Count>1) return false;
            foreach (var prefix in peers.Prefixes)
                if (prefix.owner!="midnight.frontiers" ||
                    prefix.PatchMethod.DeclaringType?.FullName!="Frontiers.Keep" ||
                    prefix.PatchMethod.Name!="BuildTickPrefix" || prefix.PatchMethod.ReturnType!=typeof(bool))
                    return false;
            foreach (var postfix in peers.Postfixes)
                if (postfix.owner!="hello.world.walls" ||
                    postfix.PatchMethod.DeclaringType?.FullName!="HelloWorld.WallBuilder" ||
                    postfix.PatchMethod.Name!="Postfix" || postfix.PatchMethod.ReturnType!=typeof(void))
                    return false;
            return true;
        }
        // Bind from an opted-in, owned mod only. Decline ambiguous existing hooks.
        internal static bool Bind(Harmony h) {
            var hit=AccessTools.DeclaredMethod(typeof(Building),"getHit",new[]{typeof(float),typeof(bool),typeof(AttackType),typeof(BaseSimObject),typeof(bool),typeof(bool),typeof(bool)});
            var ruin=AccessTools.DeclaredMethod(typeof(Building),"startMakingRuins",Type.EmptyTypes);
            var war=AccessTools.DeclaredMethod(typeof(WarManager),"endWar",new[]{typeof(War),typeof(WarWinner)});
            var tick=NativePostwarBuildChoice.Target;
            if (hit==null || ruin==null || war==null || tick==null) {
                BindingStatus="unsupported native signature: "+(hit==null?"getHit":ruin==null?"startMakingRuins":war==null?"endWar":"buildTick");
                return false;
            }
            var patches=Harmony.GetPatchInfo(tick);
            if (!KnownBuildTickPeers(patches)) {
                BindingStatus="unreviewed buildTick patch(es): "+String.Join(", ",patches.Owners);
                return false;
            }
            HarmonyMethod H(string name)=>new HarmonyMethod(typeof(NativePostwarRecovery),name);
            string stage="getHit";
            try {
                h.Patch(hit,H(nameof(BeforeHit)),H(nameof(AfterHit)),finalizer:H(nameof(FinishHit)));
                stage="startMakingRuins";
                h.Patch(ruin,prefix:H(nameof(BeforeRuins)));
                stage="endWar";
                h.Patch(war,postfix:H(nameof(AfterWar)));
                stage="buildTick";
                // Read only the native outcome before a Walls postfix can
                // associate its separate project with this same city.
                var afterNative=H(nameof(AfterBuild));
                afterNative.priority=Priority.First;
                afterNative.before=new[]{"hello.world.walls"};
                h.Patch(tick,postfix:afterNative,transpiler:new HarmonyMethod(typeof(NativePostwarBuildChoice),nameof(NativePostwarBuildChoice.Rewrite)));
                if (!NativePostwarBuildChoice.SelectorRewritten) {
                    BindingStatus="buildTick selector refused: "+NativePostwarBuildChoice.SelectorStatus;
                    h.UnpatchSelf();
                    return false;
                }
                NativePostwarBuildChoice.SelectPreferred=Prefer;
                BindingStatus="bound";
                return true;
            } catch (Exception ex) {
                BindingStatus=stage+" patch failed: "+ex.GetType().Name+": "+ex.GetBaseException().Message;
                NativePostwarBuildChoice.SelectPreferred=null;
                // Uses a feature-specific owner provided by the caller.
                h.UnpatchSelf();
                return false;
            }
        }
    }
}
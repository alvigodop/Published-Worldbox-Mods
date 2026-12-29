using System;
using System.Reflection;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Observe the native load boundary and defer reattachment to the loader
    // update loop (never re-patch ordinary callback code mid-dispatch).
    internal sealed class RuntimeWorldBoundary : IDisposable
    {
        private const string PatchId="drift.worldbox.fortification.runtime.world";
        private static RuntimeWorldBoundary active;
        private readonly Harmony harmony = new Harmony(PatchId);
        private readonly MethodInfo clear, ready;
        private readonly Func<MapBox,MapStats,bool> loaderAdmits;
        private MapBox announced;
        private MapStats epoch;
        private bool pending;

        internal RuntimeWorldBoundary(Func<MapBox,MapStats,bool> confirmNativeLoad)
        {
            if(active!=null) throw new InvalidOperationException("Only one native load observer can be active.");
            loaderAdmits=confirmNativeLoad ?? throw new ArgumentNullException(nameof(confirmNativeLoad));
            clear=Exact("clearWorld");
            ready=Exact("finishingUpLoading");
            active=this;
            try
            {
                harmony.Patch(clear,prefix:new HarmonyMethod(Method(nameof(BeforeClear))));
                harmony.Patch(ready,postfix:new HarmonyMethod(Method(nameof(AfterReady))));
            }
            catch { Dispose(); throw; }
        }

        private static MethodInfo Exact(string name)
        {
            var m=AccessTools.DeclaredMethod(typeof(MapBox),name,Type.EmptyTypes);
            if(m==null || m.IsStatic || m.ReturnType!=typeof(void))
                throw new InvalidOperationException("Native world boundary signature drift: "+name);
            return m;
        }

        private static MethodInfo Method(string name) =>
            typeof(RuntimeWorldBoundary).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);

        private static void BeforeClear(MapBox __instance)
        {
            var run=active;
            if(run!=null && ReferenceEquals(World.world,__instance))
            {
                run.announced=null;
                run.epoch=null;
                run.pending=false;
            }
        }
        private static void AfterReady(MapBox __instance)
        {
            var run=active;
            if(run==null || !ReferenceEquals(World.world,__instance) || __instance.map_stats==null) return;
            run.announced=__instance;
            run.epoch=__instance.map_stats;
            run.pending=true;
        }

        internal MapStats CurrentMap() =>
            announced!=null && ReferenceEquals(World.world,announced) &&
                ReferenceEquals(announced.map_stats,epoch) && loaderAdmits(announced,epoch) ? epoch : null;

        internal bool TryTakeReadyMap(out MapStats candidate)
        {
            candidate=CurrentMap();
            if(!pending || candidate==null || announced.isGameplayControlsLocked()) return false;
            pending=false;
            return true;
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(clear,HarmonyPatchType.Prefix,PatchId);
            harmony.Unpatch(ready,HarmonyPatchType.Postfix,PatchId);
            announced=null;
            epoch=null;
            pending=false;
            active=null;
        }
    }
}

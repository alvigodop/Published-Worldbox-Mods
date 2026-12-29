using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Optional, exact admitted area-blast candidate. Preserve the native
    // damage mechanics and cancel an unsafe mixed footprint before any write.
    internal sealed class RuntimeSiegeBlastHook : IDisposable
    {
        private const string PatchId="drift.worldbox.fortification.runtime.siege-blast";
        private static RuntimeSiegeBlastHook active;
        private readonly Harmony harmony=new Harmony(PatchId);
        private readonly MethodInfo target;
        private readonly RuntimeStructureOwnership ownership;
        private readonly NativeSiegeBlastFootprint native;

        internal RuntimeSiegeBlastHook(Assembly reviewed,RuntimeStructureOwnership confirmed,
            Func<Assembly,bool> admitted)
        {
            if(active!=null || reviewed==null || admitted==null || !admitted(reviewed))
                throw new InvalidOperationException("Exact native siege package must be admitted.");
            ownership=confirmed ?? throw new ArgumentNullException(nameof(confirmed));
            native=new NativeSiegeBlastFootprint(reviewed);
            var wall=reviewed.GetType("HelloWorld.WallBuilder",true);
            target=AccessTools.DeclaredMethod(wall,"BlastWalls",new[]{typeof(WorldTile),typeof(int)});
            if(target==null || !target.IsStatic || target.ReturnType!=typeof(void) || target.ContainsGenericParameters)
                throw new InvalidOperationException("Native blast method contract drift.");
            if(Harmony.GetPatchInfo(target)?.Owners.Count>0)
                throw new InvalidOperationException("Unreviewed native blast patch already owns this leaf.");
            active=this;
            try
            {
                harmony.Patch(target,prefix:new HarmonyMethod(Method(nameof(Before))),
                    finalizer:new HarmonyMethod(Method(nameof(After))));
            }
            catch { Dispose(); throw; }
        }
        private static MethodInfo Method(string name) =>
            typeof(RuntimeSiegeBlastHook).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);

        private static bool Before(WorldTile __0,int __1,out List<WorldTile> __state)
        {
            __state=null;
            var run=active;
            if(run==null || !run.native.TryRead(__0,__1,out var affected)) return false;
            if(affected.Count==0) return true;
            if(!run.ownership.CanMaintainAll(Provider.WallsAndSieges,affected)) return false;
            __state=affected;
            return true;
        }

        private static void After(List<WorldTile> __state)
        {
            var run=active;
            // This installed Harmony build exposes __runOriginal in the
            // prefix, not in a finalizer. Non-null state exists only when
            // our sole admitted prefix granted a real original call.
            if(run==null || __state==null) return;
            // The original blast can stop early. Retire only proven physical
            // removals, never every member of the authorized set.
            foreach(var tile in __state)
                if(tile!=null && !tile.Type.wall) run.ownership.ConfirmNativeWallsDecay(tile);
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(target,HarmonyPatchType.Prefix,PatchId);
            harmony.Unpatch(target,HarmonyPatchType.Finalizer,PatchId);
            active=null;
        }
    }
}

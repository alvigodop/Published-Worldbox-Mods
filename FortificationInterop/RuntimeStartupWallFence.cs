using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Hold only the original wall schedulers until the epoch is admitted.
    // Do not pause the game or replace any political/native city behavior.
    internal sealed class RuntimeStartupWallFence : IDisposable
    {
        private const string Id="drift.worldbox.fortification.runtime.startup";
        private static RuntimeStartupWallFence active;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly List<MethodInfo> installed=new List<MethodInfo>();
        private readonly Func<bool> ready;

        internal RuntimeStartupWallFence(Assembly front,Assembly siege,Func<bool> isReady)
        {
            if(active!=null || isReady==null) throw new InvalidOperationException("Startup wall fence duplicated.");
            ready=isReady;
            var fw=front.GetType("Frontiers.Walls",true);
            var sw=siege.GetType("HelloWorld.WallBuilder",true);
            var methods=new[]
            {
                Exact(fw,"VisitNext",typeof(List<City>)), Exact(fw,"SweepRuins"), Exact(sw,"Postfix",typeof(City))
            };
            foreach(var m in methods)
                if(Harmony.GetPatchInfo(m)?.Owners.Count>0)
                    throw new InvalidOperationException("Unreviewed startup scheduler hook: "+m.Name);
            active=this;
            try
            {
                foreach(var m in methods)
                {
                    installed.Add(m);
                    harmony.Patch(m,prefix:new HarmonyMethod(AccessTools.DeclaredMethod(typeof(RuntimeStartupWallFence),
                        nameof(AllowSchedule))));
                    if(Harmony.GetPatchInfo(m)?.Prefixes.Count(x=>x.owner==Id)!=1)
                        throw new InvalidOperationException("Startup fence registration did not stick.");
                }
            }
            catch { Dispose();throw; }
        }

        private static MethodInfo Exact(Type owner,string name,params Type[] args)
        {
            var m=AccessTools.DeclaredMethod(owner,name,args);
            if(m==null || !m.IsStatic || m.ReturnType!=typeof(void) || m.ContainsGenericParameters)
                throw new InvalidOperationException("Unreviewed native wall scheduler: "+name);
            return m;
        }

        // Permit only our exact startup prefix when the same reviewed
        // native SweepRuins leaf gains the runtime cleanup transpiler.
        internal static bool IsOurPrefix(Patch patch) => patch!=null && patch.owner==Id &&
            Equals(patch.PatchMethod,AccessTools.DeclaredMethod(typeof(RuntimeStartupWallFence),nameof(AllowSchedule)));

        private static bool AllowSchedule() => active?.ready()==true;

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            foreach(var m in installed) harmony.Unpatch(m,HarmonyPatchType.Prefix,Id);
            installed.Clear();active=null;
        }
    }
}


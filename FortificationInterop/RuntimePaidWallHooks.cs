using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Separate from the existing controlled proof hooks: an opt-in candidate
    // for the exact paid-wall callsites in an ordinary native update.
    // A loader must provide admission and lease callbacks, not call this
    // simply because there are two types with matching names.
    internal sealed class RuntimePaidWallHooks : IDisposable
    {
        private static RuntimePaidWallHooks active;
        private readonly Harmony harmony = new Harmony("drift.worldbox.fortification.runtime.paid-wall");
        private readonly RuntimePlacementBridge bridge;
        private readonly Func<bool> admittedWorld;
        private readonly MethodInfo visit, fall, paint, registry, place, other, terraform;
        private readonly Func<WorldTile,City,bool> nativeOther;
        private readonly List<MethodInfo> installed = new List<MethodInfo>();
        private sealed class Frame
        {
            internal Frame Parent;
            internal Provider Provider;
            internal IDisposable Scope;
            internal bool AttemptedEnter;
        }
        [ThreadStatic] private static Frame frame;

        private RuntimePaidWallHooks(Assembly f,Assembly s,RuntimePlacementBridge placement,Func<bool> activeWorld)
        {
            bridge=placement;
            admittedWorld=activeWorld;
            var walls=f.GetType("Frontiers.Walls",true);
            var fRegistry=f.GetType("Frontiers.WallRegistry",true);
            var builder=s.GetType("HelloWorld.WallBuilder",true);
            visit=Exact(walls,"Visit",typeof(void),typeof(City));
            fall=Exact(walls,"Fell",typeof(bool),typeof(WorldTile),typeof(City));
            paint=Exact(walls,"Paint",typeof(void),typeof(WorldTile),typeof(TopTileType));
            registry=Exact(fRegistry,"Add",typeof(void),typeof(WorldTile));
            var state=s.GetType("HelloWorld.CityState",true);
            var style=s.GetType("HelloWorld.WallStyle",true);
            place=Exact(builder,"PlaceWalls",typeof(void),typeof(City),state,style,typeof(bool));
            other=Exact(builder,"InsideOtherRing",typeof(bool),typeof(WorldTile),typeof(City));
            terraform=Exact(typeof(MapAction),"terraformTop",typeof(void),typeof(WorldTile),typeof(TopTileType),typeof(bool));
            nativeOther=(Func<WorldTile,City,bool>)other.CreateDelegate(typeof(Func<WorldTile,City,bool>));
            foreach(var target in new[]{visit,place})
            {
                var info=Harmony.GetPatchInfo(target);
                if(info!=null && (info.Prefixes.Count!=0 || info.Postfixes.Count!=0 ||
                    info.Transpilers.Count!=0 || info.Finalizers.Count!=0))
                    throw new InvalidOperationException("An unreviewed wall allocator patch is present: "
                        +target+" owners="+string.Join(", ",info.Owners));
            }
            // Prepare both original bodies before registering either; neither
            // provider should be left halfway inside a different ownership rule.
            FrontiersRewrite(Original(visit));
            WallsRewrite(Original(place));
        }

        internal static RuntimePaidWallHooks Attach(Assembly f,Assembly s,RuntimePlacementBridge bridge,
            Func<Assembly,bool> admittedModule,Func<bool> admittedWorld)
        {
            if(active!=null || f==null || s==null || f==s || bridge==null ||
                admittedModule==null || admittedWorld==null || !admittedWorld() ||
                !admittedModule(f) || !admittedModule(s))
                throw new InvalidOperationException("Exact runtime world and modules must be admitted.");
            var run=new RuntimePaidWallHooks(f,s,bridge,admittedWorld);
            active=run;
            try
            {
                run.Patch(run.visit,nameof(FrontiersIL),nameof(StartFrontiers));
                run.Patch(run.place,nameof(WallsIL),nameof(StartSiege));
                return run;
            }
            catch
            {
                run.Dispose();
                throw;
            }
        }

        private void Patch(MethodInfo method,string rewrite,string enter)
        {
            installed.Add(method);
            harmony.Patch(method,prefix: new HarmonyMethod(Hook(enter)),
                transpiler: new HarmonyMethod(Hook(rewrite)),
                finalizer: new HarmonyMethod(Hook(nameof(Finish))));
            var info=Harmony.GetPatchInfo(method);
            if(info==null || !info.Prefixes.Any(x=>x.owner==harmony.Id) || !info.Transpilers.Any(x=>x.owner==harmony.Id) ||
                !info.Finalizers.Any(x=>x.owner==harmony.Id))
                throw new InvalidOperationException("Wall allocator ownership patch registration was not witnessed.");
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            while(frame!=null) Finish(frame);
            foreach(var method in installed)
            {
                harmony.Unpatch(method,HarmonyPatchType.Prefix,harmony.Id);
                harmony.Unpatch(method,HarmonyPatchType.Transpiler,harmony.Id);
                harmony.Unpatch(method,HarmonyPatchType.Finalizer,harmony.Id);
            }
            installed.Clear();
            active=null;
        }

        private static MethodInfo Exact(Type type,string name,Type result,params Type[] args)
        {
            var m=AccessTools.DeclaredMethod(type,name,args);
            if(m==null || !m.IsStatic || m.ReturnType!=result || m.ContainsGenericParameters)
                throw new InvalidOperationException("Paid wall method drift: "+type.FullName+"."+name);
            return m;
        }

        private static MethodInfo Hook(string name) => typeof(RuntimePaidWallHooks).GetMethod(name,
            BindingFlags.NonPublic | BindingFlags.Static);
        private static List<CodeInstruction> Original(MethodInfo method)
        {
            ILGenerator ignored;
            return PatchProcessor.GetOriginalInstructions(method,out ignored);
        }

        private List<CodeInstruction> FrontiersRewrite(List<CodeInstruction> body) =>
            NativePlacementReadback.AfterFrontiersRegistry(
                FrontiersLoopGate.Prepare(body,fall,Hook(nameof(DenyFrontiers))),paint,registry,
                Hook(nameof(AfterFrontiers)));
        private List<CodeInstruction> WallsRewrite(List<CodeInstruction> body) =>
            NativePlacementReadback.WrapSiegeTerrainCommit(
                PlacementCallsite.Rewrite(body,other,Hook(nameof(DenySiege))),terraform,
                Hook(nameof(CommitSiege)));
        private static IEnumerable<CodeInstruction> FrontiersIL(IEnumerable<CodeInstruction> body) =>
            active.FrontiersRewrite(body.ToList());
        private static IEnumerable<CodeInstruction> WallsIL(IEnumerable<CodeInstruction> body) =>
            active.WallsRewrite(body.ToList());

        private static bool DenyFrontiers(WorldTile tile,City city)
        {
            var run=active;
            if(run==null || !run.admittedWorld() || frame?.Provider!=Provider.Frontiers ||
                frame.Parent!=null) return true;
            if(!frame.AttemptedEnter)
            {
                frame.AttemptedEnter=true;
                frame.Scope=run.bridge.TryEnter(city,Provider.Frontiers);
            }
            return run.bridge.DenyNewWall(tile,city,Provider.Frontiers);
        }
        private static bool DenySiege(WorldTile tile,City city)
        {
            var run=active;
            if(run==null || !run.admittedWorld() || frame?.Provider!=Provider.WallsAndSieges ||
                frame.Parent!=null || run.nativeOther(tile,city)) return true;
            if(!frame.AttemptedEnter)
            {
                frame.AttemptedEnter=true;
                frame.Scope=run.bridge.TryEnter(city,Provider.WallsAndSieges);
            }
            return run.bridge.DenyNewWall(tile,city,Provider.WallsAndSieges);
        }
        private static void AfterFrontiers(WorldTile tile,City city,TopTileType expected)
        {
            active?.bridge.ObserveNativeCommit(tile,city,expected,Provider.Frontiers);
        }
        private static void CommitSiege(WorldTile tile,TopTileType expected,bool update,City city)
        {
            MapAction.terraformTop(tile,expected,update);
            active?.bridge.ObserveNativeCommit(tile,city,expected,Provider.WallsAndSieges);
        }
        private static void StartFrontiers(out Frame __state) => Begin(Provider.Frontiers,out __state);
        private static void StartSiege(out Frame __state) => Begin(Provider.WallsAndSieges,out __state);
        private static void Begin(Provider provider,out Frame state)
        {
            state=new Frame { Provider=provider, Parent=frame };
            frame=state;
        }
        private static void Finish(Frame __state)
        {
            if(__state==null || !ReferenceEquals(__state,frame)) return;
            frame=__state.Parent;
            __state.Scope?.Dispose();
        }
    }
}

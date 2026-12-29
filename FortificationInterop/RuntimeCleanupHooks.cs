using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Native cleanup leaves only. Keep the provider's eligibility rules,
    // native queue and normal debit/counter; fence foreign or unknown terrain.
    internal sealed class RuntimeCleanupHooks : IDisposable
    {
        private const string PatchId="drift.worldbox.fortification.runtime.cleanup";
        private static RuntimeCleanupHooks active;
        private readonly Harmony harmony = new Harmony(PatchId);
        private readonly List<MethodInfo> touched = new List<MethodInfo>();
        private readonly RuntimeStructureOwnership ownership;
        private readonly MethodInfo sweep,remove,isWall,decay,living,terra,salvage;
        private readonly Func<WorldTile,bool> protectedByLiving;

        internal RuntimeCleanupHooks(Assembly f,Assembly s,RuntimeStructureOwnership nativeOwners,
            Func<Assembly,bool> admitted)
        {
            if(active!=null || f==null || s==null || f==s || admitted==null || !admitted(f) || !admitted(s))
                throw new InvalidOperationException("Exact admitted coexistence modules required for maintenance.");
            ownership=nativeOwners ?? throw new ArgumentNullException(nameof(nativeOwners));
            var fWalls=f.GetType("Frontiers.Walls",true);
            var fRegistry=f.GetType("Frontiers.WallRegistry",true);
            var sWalls=s.GetType("HelloWorld.WallBuilder",true);
            sweep=Exact(fWalls,"SweepRuins",typeof(void));
            salvage=Exact(fWalls,"Salvage",typeof(void),typeof(WorldTile),typeof(City),
                f.GetType("Frontiers.Walls+Plan",true));
            remove=Exact(fRegistry,"Remove",typeof(void),typeof(WorldTile));
            isWall=Exact(fWalls,"IsWallType",typeof(bool),typeof(TopTileType));
            decay=Exact(sWalls,"DecayTick",typeof(void));
            living=Exact(sWalls,"ProtectedByLiving",typeof(bool),typeof(WorldTile));
            terra=Exact(typeof(MapAction),"terraformTop",typeof(void),typeof(WorldTile),typeof(TopTileType),typeof(bool));
            protectedByLiving=(Func<WorldTile,bool>)living.CreateDelegate(typeof(Func<WorldTile,bool>));
            foreach(var method in new[]{sweep,decay,salvage})
            {
                var patch=Harmony.GetPatchInfo(method);
                if(patch==null || patch.Owners.Count==0) continue;
                bool startupOnly=method==sweep && patch.Prefixes.Count==1 &&
                    RuntimeStartupWallFence.IsOurPrefix(patch.Prefixes[0]) &&
                    patch.Postfixes.Count==0 && patch.Transpilers.Count==0 && patch.Finalizers.Count==0;
                if(!startupOnly)
                    throw new InvalidOperationException("Native cleanup already has an unreviewed patch: "+method);
            }
            RewriteSweep(Original(sweep));
            RewriteDecay(Original(decay));
            active=this;
            try
            {
                Patch(sweep,nameof(Sweep));
                Patch(decay,nameof(Decay));
                touched.Add(salvage);
                harmony.Patch(salvage,prefix:new HarmonyMethod(Method(nameof(AllowFrontiersSalvage))));
                if(Harmony.GetPatchInfo(salvage)?.Prefixes.Count(p=>p.owner==PatchId)!=1)
                    throw new InvalidOperationException("Exact native salvage hook was not applied.");
            }
            catch { Dispose(); throw; }
        }

        private static MethodInfo Exact(Type type,string name,Type result,params Type[] args)
        {
            var m=AccessTools.DeclaredMethod(type,name,args);
            if(m==null || !m.IsStatic || m.ReturnType!=result || m.ContainsGenericParameters)
                throw new InvalidOperationException("Native cleanup contract drift: "+type.FullName+"."+name);
            return m;
        }
        private static MethodInfo Method(string name) =>
            typeof(RuntimeCleanupHooks).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);
        private static List<CodeInstruction> Original(MethodInfo method)
        {
            ILGenerator generator;
            return PatchProcessor.GetOriginalInstructions(method,out generator);
        }
        private List<CodeInstruction> RewriteSweep(IList<CodeInstruction> body) =>
            FrontiersCleanupGate.Prepare(body,isWall,remove,Method(nameof(DenyFrontiers)));
        private List<CodeInstruction> RewriteDecay(IList<CodeInstruction> body)
        {
            var next=WallsDecayGate.Prepare(body,living,terra,Method(nameof(DenySiege)));
            var locations=next.Where(i=>i.opcode==OpCodes.Call && Equals(i.operand,terra)).ToArray();
            if(locations.Length!=1 || locations[0].blocks.Count!=0 ||
                locations[0].labels.Count!=0)
                throw new InvalidOperationException("Native wall expiry writer no longer matches the reviewed call.");
            locations[0].operand=Method(nameof(ApplyConfirmedDecay));
            return next;
        }

        private static void ApplyConfirmedDecay(WorldTile tile,TopTileType top,bool update)
        {
            var current=active;
            bool confirmed=current!=null && current.ownership.Read(tile)==WitnessedOwner.WallsAndSieges;
            // Keep the real native write and any error behavior. Record
            // relinquishment only for a corroborated original owner's decay.
            MapAction.terraformTop(tile,top,update);
            if(confirmed) current.ownership.ConfirmNativeWallsDecay(tile);
        }
        private static IEnumerable<CodeInstruction> Sweep(IEnumerable<CodeInstruction> body) =>
            active.RewriteSweep(body.ToList());
        private static IEnumerable<CodeInstruction> Decay(IEnumerable<CodeInstruction> body) =>
            active.RewriteDecay(body.ToList());
        // Validate the entire native salvage action before terrain, refund,
        // counters or registry bookkeeping. The original owner can still
        // remove and refund a verified obsolete wall through this leaf.
        private static bool AllowFrontiersSalvage(WorldTile __0) => !DenyFrontiers(__0);
        private static bool DenyFrontiers(WorldTile tile) =>
            active==null || active.ownership.Read(tile)!=WitnessedOwner.Frontiers;
        private static bool DenySiege(WorldTile tile) =>
            active==null || active.protectedByLiving(tile) ||
                active.ownership.Read(tile)!=WitnessedOwner.WallsAndSieges;

        private void Patch(MethodInfo target,string transform)
        {
            touched.Add(target);
            harmony.Patch(target,transpiler:new HarmonyMethod(Method(transform)));
            if(Harmony.GetPatchInfo(target)?.Transpilers.Count(p=>p.owner==PatchId)!=1)
                throw new InvalidOperationException("Exact native cleanup hook was not applied.");
        }
        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            foreach(var method in touched)
            {
                harmony.Unpatch(method,HarmonyPatchType.Transpiler,PatchId);
                harmony.Unpatch(method,HarmonyPatchType.Prefix,PatchId);
            }
            touched.Clear();
            active=null;
        }
    }
}

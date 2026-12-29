using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Use the origin selected by the original allocator. The exact square
    // is checked before any shared wall-HP write, not after the breach.
    internal sealed class RuntimeSiegeDamageHook : IDisposable
    {
        private const string Id="drift.worldbox.fortification.runtime.siege-damage";
        private static RuntimeSiegeDamageHook active;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly RuntimeStructureOwnership ownership;
        private readonly MethodInfo method;
        private readonly FieldInfo planTiles, tile, x;
        private readonly Type cityState;
        private sealed class Frame { internal Frame Parent; internal List<WorldTile> Affected; }
        [ThreadStatic] private static Frame frame;

        internal RuntimeSiegeDamageHook(Assembly siege,RuntimeStructureOwnership nativeOwnership)
        {
            if(active!=null || nativeOwnership==null) throw new InvalidOperationException("Duplicate siege damage boundary.");
            ownership=nativeOwnership;
            var wall=siege.GetType("HelloWorld.WallBuilder",true);
            cityState=siege.GetType("HelloWorld.CityState",true);
            var item=siege.GetType("HelloWorld.PlanItem",true);
            planTiles=AccessTools.DeclaredField(cityState,"plan_tiles");
            tile=AccessTools.DeclaredField(item,"tile");
            x=AccessTools.DeclaredField(typeof(WorldTile),"x");
            method=AccessTools.DeclaredMethod(wall,"WallDamage",new[]{typeof(City),typeof(WorldTile),typeof(float),typeof(int)});
            var info=method?.GetMethodBody();
            if(planTiles?.FieldType!=typeof(HashSet<WorldTile>) || tile?.FieldType!=typeof(WorldTile) ||
               x?.FieldType!=typeof(int) || method==null || !method.IsStatic || method.ReturnType!=typeof(bool) ||
               info==null || info.LocalVariables.Count<4 || info.LocalVariables[0].LocalType!=cityState ||
               info.LocalVariables[2].LocalType!=typeof(HashSet<WorldTile>) || info.LocalVariables[3].LocalType!=item ||
               Harmony.GetPatchInfo(method)?.Owners.Count>0)
                throw new InvalidOperationException("Unreviewed native wall damage contract.");
            ILGenerator gen;
            Prepare(PatchProcessor.GetOriginalInstructions(method,out gen),gen);
            active=this;
            try
            {
                harmony.Patch(method,prefix:new HarmonyMethod(OwnMethod(nameof(Begin))),
                    transpiler:new HarmonyMethod(OwnMethod(nameof(Rewrite))),finalizer:new HarmonyMethod(OwnMethod(nameof(Finish))));
                var registered=Harmony.GetPatchInfo(method);
                if(registered==null || registered.Prefixes.Count(i=>i.owner==Id)!=1 ||
                   registered.Transpilers.Count(i=>i.owner==Id)!=1 || registered.Finalizers.Count(i=>i.owner==Id)!=1)
                    throw new InvalidOperationException("Native siege damage boundary did not register.");
            }
            catch { Dispose();throw; }
        }

        private static MethodInfo OwnMethod(string n) => AccessTools.DeclaredMethod(typeof(RuntimeSiegeDamageHook),n);
        private static bool LoadsLocal(CodeInstruction i,int value)
        {
            if(value==0 && i.opcode==OpCodes.Ldloc_0 || value==1 && i.opcode==OpCodes.Ldloc_1 ||
               value==2 && i.opcode==OpCodes.Ldloc_2 || value==3 && i.opcode==OpCodes.Ldloc_3) return true;
            if(i.opcode!=OpCodes.Ldloc && i.opcode!=OpCodes.Ldloc_S) return false;
            if(i.operand is LocalBuilder builder) return builder.LocalIndex==value;
            if(i.operand is LocalVariableInfo slot) return slot.LocalIndex==value;
            return i.operand is byte || i.operand is short || i.operand is int ?
                Convert.ToInt32(i.operand)==value : false;
        }

        private List<CodeInstruction> Prepare(IList<CodeInstruction> body,ILGenerator gen)
        {
            var nativeAnchors=Enumerable.Range(3,body.Count-10).Where(i=>
                LoadsLocal(body[i],3) && body[i+1].opcode==OpCodes.Ldfld && Equals(body[i+1].operand,tile) &&
                body[i+2].opcode==OpCodes.Ldfld && Equals(body[i+2].operand,x) &&
                body[i+3].opcode==OpCodes.Ldc_I4_4 && body[i+4].opcode==OpCodes.Div &&
                body[i+5].opcode==OpCodes.Conv_I8 && body[i+6].opcode==OpCodes.Ldc_I4 &&
                Convert.ToInt32(body[i+6].operand)==100000).ToArray();
            if(nativeAnchors.Length!=1) throw new InvalidOperationException("Native wall damage key anchor changed (matches "+
                nativeAnchors.Length+").");
            var candidates=nativeAnchors.Where(i=>i>=4 &&
                (body[i-4].opcode==OpCodes.Brfalse_S || body[i-4].opcode==OpCodes.Brfalse) &&
                body[i-3].opcode==OpCodes.Ldc_I4_0 &&
                (body[i-2].opcode==OpCodes.Stloc_S || body[i-2].opcode==OpCodes.Stloc) &&
                (body[i-1].opcode==OpCodes.Br || body[i-1].opcode==OpCodes.Br_S)).ToArray();
            if(candidates.Length!=1)
                throw new InvalidOperationException("Native wall damage early false return changed: "+
                    string.Join(",",body.Skip(nativeAnchors[0]-4).Take(5).Select(i=>i.opcode.Name)));
            int at=candidates[0];
            int depth=0;
            foreach(var block in body.Take(at-3).SelectMany(i=>i.blocks))
            {
                if(block.blockType==ExceptionBlockType.BeginExceptionBlock) depth++;
                if(block.blockType==ExceptionBlockType.EndExceptionBlock) depth--;
                if(depth<0) throw new InvalidOperationException("Native damage exception boundary is unbalanced.");
            }
            if(depth!=0 || body.Skip(at-3).Take(4).Any(i=>i.blocks.Count!=0))
                throw new InvalidOperationException("Wall damage authorization would cross an exception boundary.");
            var denied=gen.DefineLabel();
            var result=new List<CodeInstruction>(body.Count+7);
            for(int i=0;i<body.Count;i++)
            {
                var copy=new CodeInstruction(body[i]);
                if(i==at-3) copy.labels.Add(denied);
                if(i==at)
                {
                    var loaded=new CodeInstruction(OpCodes.Ldloc_0);
                    loaded.labels.AddRange(copy.labels);copy.labels.Clear();result.Add(loaded);
                    result.Add(new CodeInstruction(OpCodes.Ldloc_3));
                    result.Add(new CodeInstruction(OpCodes.Ldfld,tile));
                    result.Add(new CodeInstruction(OpCodes.Ldloc_2));
                    result.Add(new CodeInstruction(OpCodes.Ldarg_3));
                    result.Add(new CodeInstruction(OpCodes.Call,OwnMethod(nameof(Allow))));
                    result.Add(new CodeInstruction(OpCodes.Brfalse,denied));
                }
                result.Add(copy);
            }
            return result;
        }

        private static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> body,ILGenerator generator) =>
            active.Prepare(body.ToList(),generator);
        private static void Begin(out Frame __state) { __state=new Frame { Parent=frame }; frame=__state; }
        private static bool Allow(object state,WorldTile center,HashSet<WorldTile> gateTiles,int radius)
        {
            var run=active;
            if(run==null || frame==null || frame.Parent!=null || state?.GetType()!=run.cityState ||
               center==null || gateTiles==null || gateTiles.Count>128 || radius<0 || radius>3 ||
               World.world==null || !(run.planTiles.GetValue(state) is HashSet<WorldTile> plan) || plan.Count>32768 ||
               !plan.Contains(center) || gateTiles.Contains(center) ||
               run.ownership.Read(center)!=WitnessedOwner.WallsAndSieges) return false;
            var all=new List<WorldTile>();
            for(int dx=-radius;dx<=radius;dx++)
                for(int dy=-radius;dy<=radius;dy++)
                {
                    var t=World.world.GetTile(center.x+dx,center.y+dy);
                    if(t!=null && t.Type.wall && !gateTiles.Contains(t) && plan.Contains(t)) all.Add(t);
                }
            if(!run.ownership.CanMaintainAll(Provider.WallsAndSieges,all)) return false;
            frame.Affected=all;
            return true;
        }

        private static void Finish(Frame __state)
        {
            var run=active;
            if(__state==null || !ReferenceEquals(frame,__state)) return;
            frame=__state.Parent;
            if(run==null || __state.Affected==null) return;
            foreach(var tile in __state.Affected)
                if(tile!=null && !tile.Type.wall) run.ownership.ConfirmNativeWallsDecay(tile);
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(method,HarmonyPatchType.Prefix,Id);
            harmony.Unpatch(method,HarmonyPatchType.Transpiler,Id);
            harmony.Unpatch(method,HarmonyPatchType.Finalizer,Id);
            active=null;
        }
    }
}


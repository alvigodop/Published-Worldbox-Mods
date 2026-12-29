using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    internal sealed class RuntimeSiegeUpgradeHook : IDisposable
    {
        private const string Id="drift.worldbox.fortification.runtime.siege-upgrade";
        private static RuntimeSiegeUpgradeHook active;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly RuntimeStructureOwnership ownership;
        private readonly MethodInfo method, paint;
        private readonly Type style, cityState;
        internal bool Faulted { get; private set; }

        internal RuntimeSiegeUpgradeHook(Assembly siege,RuntimeStructureOwnership owner)
        {
            if(active!=null || owner==null) throw new InvalidOperationException("Duplicate siege upgrade boundary.");
            ownership=owner;
            var wall=siege.GetType("HelloWorld.WallBuilder",true);
            style=siege.GetType("HelloWorld.WallStyle",true);
            cityState=siege.GetType("HelloWorld.CityState",true);
            method=AccessTools.DeclaredMethod(wall,"UpgradeWalls",new[]{typeof(City),cityState,style});
            paint=AccessTools.DeclaredMethod(typeof(MapAction),"terraformTop",new[]{typeof(WorldTile),typeof(TopTileType),typeof(bool)});
            if(method==null || !method.IsStatic || method.ReturnType!=typeof(void) || paint==null ||
               Harmony.GetPatchInfo(method)?.Owners.Count>0)
                throw new InvalidOperationException("Unreviewed native siege upgrade.");
            ILGenerator gen;
            Prepare(PatchProcessor.GetOriginalInstructions(method,out gen));
            active=this;
            try
            {
                harmony.Patch(method,transpiler:new HarmonyMethod(Hook(nameof(Rewrite))));
                if(Harmony.GetPatchInfo(method)?.Transpilers.Count(i=>i.owner==Id)!=1)
                    throw new InvalidOperationException("Native siege upgrade hook registration failed.");
            }
            catch { Dispose(); throw; }
        }

        private static MethodInfo Hook(string n) => AccessTools.DeclaredMethod(typeof(RuntimeSiegeUpgradeHook),n);
        private static bool Field(CodeInstruction i,Type t,string n) =>
            i.opcode==OpCodes.Ldfld && i.operand is FieldInfo f && f.DeclaringType==t && f.Name==n;

        private List<CodeInstruction> Prepare(IList<CodeInstruction> ins)
        {
            int[] paints=Enumerable.Range(4,ins.Count-4).Where(i=>ins[i].opcode==OpCodes.Call &&
                Equals(ins[i].operand,paint) && Field(ins[i-2],style,"upgrade_tile") &&
                ins[i-4].opcode==OpCodes.Ldloc_S).ToArray();
            if(paints.Length!=1) throw new InvalidOperationException("Native siege upgrade paint anchor changed.");
            int p=paints[0];
            var economic=Enumerable.Range(1,p-2)
                .Where(i=>ins[i].opcode==OpCodes.Ldarg_1 && Field(ins[i+1],cityState,"upgrade_credit"))
                .Where(i=>i>=7 && ins[i-5].operand is MethodInfo eq && eq.DeclaringType==typeof(string) &&
                    eq.Name=="op_Inequality" && Field(ins[i-6],style,"base_id"))
                .ToArray();
            var spots=economic.Where(i=>(ins[i-2].opcode==OpCodes.Brfalse_S || ins[i-2].opcode==OpCodes.Brfalse) &&
                (ins[i-1].opcode==OpCodes.Br || ins[i-1].opcode==OpCodes.Br_S)).ToArray();
            if(spots.Length!=1 || !(ins[spots[0]-1].operand is Label skip) ||
               !ins.Skip(p+1).Take(13).Any(i=>i.labels.Contains(skip)) ||
               ins[spots[0]].blocks.Count!=0 || ins[p].blocks.Count!=0 || ins[p].labels.Count!=0)
                throw new InvalidOperationException("Native siege upgrade economic branch changed: anchors="+
                    economic.Length+", branches="+spots.Length);
            int at=spots[0];
            var result=new List<CodeInstruction>(ins.Count+6);
            for(int i=0;i<ins.Count;i++)
            {
                var op=new CodeInstruction(ins[i]);
                if(i==at)
                {
                    var args=new CodeInstruction(OpCodes.Ldarg_0);
                    args.labels.AddRange(op.labels);op.labels.Clear();result.Add(args);
                    result.Add(new CodeInstruction(ins[p-4].opcode,ins[p-4].operand));
                    result.Add(new CodeInstruction(OpCodes.Call,Hook(nameof(Allow))));
                    result.Add(new CodeInstruction(OpCodes.Brfalse,skip));
                }
                if(i==p)
                {
                    result.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    op.operand=Hook(nameof(Apply));
                }
                result.Add(op);
            }
            return result;
        }

        private static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions) =>
            active.Prepare(instructions.ToList());

        private static bool Allow(City city,WorldTile tile) =>
            active!=null && !active.Faulted && active.ownership.CanUpgradeSiegeWall(city,tile);

        private static void Apply(WorldTile tile,TopTileType surface,bool include,City city)
        {
            MapAction.terraformTop(tile,surface,include);
            var run=active;
            if(run!=null && !run.ownership.ConfirmSiegeWallUpgrade(city,tile,surface)) run.Faulted=true;
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(method,HarmonyPatchType.Transpiler,Id);
            active=null;
        }
    }
}


using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Write-site pilot for the three reviewed HandleGates branches. An
    // ownership veto skips the whole per-gate native state transition.
    internal sealed class RuntimeSiegeGateWrites : IDisposable
    {
        private const string Id="drift.worldbox.fortification.runtime.siege-gate-writes";
        private static RuntimeSiegeGateWrites active;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly RuntimeStructureOwnership owner;
        private readonly GateReservations reservations;
        private readonly NativeObservation policy;
        private readonly MethodInfo target,paint;
        internal bool Faulted { get; private set; }

        internal RuntimeSiegeGateWrites(Assembly siege,RuntimeStructureOwnership ownership,
            GateReservations nativeReservations,NativeObservation enacted)
        {
            if(active!=null || ownership==null || nativeReservations==null || enacted==null)
                throw new InvalidOperationException("One exact native siege gate writer is required.");
            owner=ownership; reservations=nativeReservations; policy=enacted;
            var builder=siege.GetType("HelloWorld.WallBuilder",true);
            target=AccessTools.DeclaredMethod(builder,"HandleGates",new[]{typeof(City),
                siege.GetType("HelloWorld.CityState",true),siege.GetType("HelloWorld.WallStyle",true)});
            paint=AccessTools.DeclaredMethod(typeof(MapAction),"terraformTop",
                new[]{typeof(WorldTile),typeof(TopTileType),typeof(bool)});
            if(target==null || !target.IsStatic || target.ReturnType!=typeof(void) || paint==null ||
                Harmony.GetPatchInfo(target)?.Owners.Count>0)
                throw new InvalidOperationException("Unreviewed native gate writer or patch.");
            ILGenerator ignored;
            Prepare(PatchProcessor.GetOriginalInstructions(target,out ignored));
            active=this;
            try
            {
                harmony.Patch(target,transpiler:new HarmonyMethod(Method(nameof(Rewrite))));
                if(Harmony.GetPatchInfo(target)?.Transpilers.Count(p=>p.owner==Id)!=1)
                    throw new InvalidOperationException("Native gate write hook not registered.");
            }
            catch { Dispose();throw; }
        }

        private static MethodInfo Method(string name) =>
            AccessTools.DeclaredMethod(typeof(RuntimeSiegeGateWrites),name);

        private static bool Field(CodeInstruction i,OpCode op,Type type,string name) =>
            i.opcode==op && i.operand is FieldInfo f && f.DeclaringType==type && f.Name==name;
        private static bool GateField(CodeInstruction i,OpCode op,string name) =>
            i.opcode==op && i.operand is FieldInfo f &&
                f.DeclaringType?.FullName=="HelloWorld.GateTile" && f.Name==name;
        private static bool Local(CodeInstruction i) => i.opcode==OpCodes.Ldloc || i.opcode==OpCodes.Ldloc_S;
        private static bool Branch(CodeInstruction i) => i.opcode==OpCodes.Br || i.opcode==OpCodes.Br_S;

        private List<CodeInstruction> Prepare(IList<CodeInstruction> input)
        {
            var ix=Enumerable.Range(0,input.Count).Where(i=>input[i].opcode==OpCodes.Call &&
                Equals(input[i].operand,paint)).ToArray();
            if(ix.Length!=3 || ix[0]<12 || ix[2]+14>=input.Count)
                throw new InvalidOperationException("Expected exactly two native closes and one native open.");
            int a=ix[0], b=ix[1], c=ix[2];
            foreach(var i in new[]{a,b})
                if(!Local(input[i-7]) || !Local(input[i-6]) ||
                    !Field(input[i-5],OpCodes.Ldfld,typeof(WorldTile),"top_type") ||
                    !GateField(input[i-4],OpCodes.Stfld,"prev") || !Local(input[i-3]) ||
                    !Field(input[i-2],OpCodes.Ldsfld,typeof(TopTileLibrary),"wall_iron") ||
                    input[i-1].opcode!=OpCodes.Ldc_I4_0)
                    throw new InvalidOperationException("Native closing sequence changed.");
            if(!Local(input[c-4]) || !Local(input[c-3]) ||
                !GateField(input[c-2],OpCodes.Ldfld,"prev") || input[c-1].opcode!=OpCodes.Ldc_I4_0 ||
                !Branch(input[a-8]) || !(input[a-8].operand is Label next))
                throw new InvalidOperationException("Native opening sequence or loop branch changed.");
            var targets=Enumerable.Range(c+1,Math.Min(23,input.Count-c-1)).Where(i=>input[i].labels.Contains(next)).ToArray();
            if(targets.Length!=1 || !input.Skip(c+1).Take(targets[0]-c-1).Any(i=>GateField(i,OpCodes.Stfld,"closed")))
                throw new InvalidOperationException("Native gate veto would skip an unreviewed continuation.");
            var starts=new[]{a-7,b-7,c-4};
            var loads=new[]{a-3,b-3,c-4};
            if(starts.Concat(ix).Any(i=>input[i].blocks.Count!=0))
                throw new InvalidOperationException("Refusing to enter or leave a gate exception block.");
            var result=new List<CodeInstruction>(input.Count+21);
            for(int i=0;i<input.Count;i++)
            {
                int start=Array.IndexOf(starts,i), site=Array.IndexOf(ix,i);
                var copy=new CodeInstruction(input[i]);
                if(start>=0)
                {
                    var enter=new CodeInstruction(OpCodes.Ldarg_0);
                    enter.labels.AddRange(copy.labels); copy.labels.Clear(); result.Add(enter);
                    result.Add(new CodeInstruction(input[loads[start]].opcode,input[loads[start]].operand));
                    result.Add(new CodeInstruction(start==2?OpCodes.Ldc_I4_0:OpCodes.Ldc_I4_1));
                    result.Add(new CodeInstruction(OpCodes.Call,Method(nameof(Allow))));
                    result.Add(new CodeInstruction(OpCodes.Brfalse,next));
                }
                if(site>=0)
                {
                    if(copy.labels.Count!=0) throw new InvalidOperationException("Unexpected native entry at gate paint.");
                    result.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    result.Add(new CodeInstruction(site==2?OpCodes.Ldc_I4_0:OpCodes.Ldc_I4_1));
                    copy.operand=Method(nameof(Apply));
                }
                result.Add(copy);
            }
            return result;
        }

        private static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> body) =>
            active.Prepare(body.ToList());

        private static bool Allow(City city,WorldTile tile,bool closing)
        {
            var run=active;
            if(run==null || run.Faulted) return false;
            if(!closing) return run.owner.Read(tile)==WitnessedOwner.WallsAndSieges;
            return run.reservations.TryFrontiersSnapshot(out var front) &&
                run.policy.TryReadEnactedPolicy(city,out int option) &&
                !front.Contains(tile.data.tile_id) && run.owner.TryPrepareSiegeGate(city,tile,option);
        }

        private static void Apply(WorldTile tile,TopTileType surface,bool skip,City city,bool closing)
        {
            MapAction.terraformTop(tile,surface,skip);
            var run=active;
            if(run==null) return;
            if(closing ? !run.owner.ConfirmSiegeGate(city,tile) : !run.owner.ConfirmSiegeGateOpen(city,tile))
                run.Faulted=true;
        }

        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(target,HarmonyPatchType.Transpiler,Id);
            active=null;
        }
    }
}


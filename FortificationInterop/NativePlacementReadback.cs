using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Live placement proofs must occur after actual writes, not when the
    // native provider merely enqueues or pays. Separately admits exact sites.
    internal static class NativePlacementReadback
    {
        private static bool IsCall(CodeInstruction i, MethodInfo method) =>
            i != null && (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) &&
            Equals(i.operand,method);
        private static bool Local(CodeInstruction i) => i != null &&
            (i.opcode == OpCodes.Ldloc || i.opcode == OpCodes.Ldloc_S ||
             i.opcode == OpCodes.Ldloc_0 || i.opcode == OpCodes.Ldloc_1 ||
             i.opcode == OpCodes.Ldloc_2 || i.opcode == OpCodes.Ldloc_3);
        private static bool Plain(CodeInstruction i) => i.labels.Count == 0 && i.blocks.Count == 0;

        private static int ExactSite(IList<CodeInstruction> body, MethodInfo method)
        {
            if (body == null || method == null)
                throw new InvalidOperationException("Native placement anchor unavailable");
            int found = -1;
            for (int i=0;i<body.Count;++i)
                if (IsCall(body[i],method))
                {
                    if (found >= 0) throw new InvalidOperationException("Ambiguous native placement anchor");
                    found=i;
                }
            if(found < 0) throw new InvalidOperationException("Native placement anchor missing");
            return found;
        }

        private static void Callback(MethodInfo callback, params Type[] args)
        {
            if(callback == null || !callback.IsStatic || callback.ReturnType != typeof(void) ||
                !callback.GetParameters().Select(p=>p.ParameterType).SequenceEqual(args))
                throw new InvalidOperationException("Native placement witness signature changed.");
        }

        internal static List<CodeInstruction> AfterFrontiersRegistry(
            IList<CodeInstruction> body, MethodInfo paint, MethodInfo register, MethodInfo confirm)
        {
            Callback(confirm,typeof(WorldTile),typeof(City),typeof(TopTileType));
            var at = ExactSite(body,register);
            if(at < 4 || at+1 >= body.Count || !IsCall(body[at-2],paint) ||
                !Local(body[at-4]) || !Local(body[at-3]) || !Local(body[at-1]) ||
                body[at-4].opcode != body[at-1].opcode ||
                !Equals(body[at-4].operand,body[at-1].operand) ||
                !Plain(body[at-3]) || !Plain(body[at-2]) || !Plain(body[at-1]) ||
                !Plain(body[at]) || body[at+1].blocks.Count != 0)
                throw new InvalidOperationException("Frontiers paid wall result no longer matches reviewed layout.");
            var rewritten = body.Select(i=>new CodeInstruction(i)).ToList();
            rewritten.InsertRange(at+1,new[] {
                new CodeInstruction(body[at-1].opcode,body[at-1].operand),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(body[at-3].opcode,body[at-3].operand),
                new CodeInstruction(OpCodes.Call,confirm)
            });
            return rewritten;
        }

        internal static List<CodeInstruction> WrapSiegeTerrainCommit(
            IList<CodeInstruction> body, MethodInfo nativeTerraform, MethodInfo commitNativeThenVerify)
        {
            Callback(commitNativeThenVerify,typeof(WorldTile),typeof(TopTileType),typeof(bool),typeof(City));
            var at=ExactSite(body,nativeTerraform);
            if(at < 1 || !Plain(body[at]) || body[at-1].opcode != OpCodes.Ldc_I4_0 ||
                body[at-1].blocks.Count != 0)
                throw new InvalidOperationException("Walls & Sieges terrain commit no longer matches reviewed layout.");
            var rewritten = body.Select(i=>new CodeInstruction(i)).ToList();
            rewritten[at].opcode=OpCodes.Call;
            rewritten[at].operand=commitNativeThenVerify;
            rewritten.Insert(at,new CodeInstruction(OpCodes.Ldarg_0));
            return rewritten;
        }
    }
}

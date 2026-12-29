using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // The due entry has already been dequeued. Preserve the native
    // ProtectedByLiving disjunction and branch before the terrain write or
    // removed counter. This does not authorize DrainMoatDue.
    public static class WallsDecayGate
    {
        public static List<CodeInstruction> Prepare(IList<CodeInstruction> input,
            MethodInfo protectedByLiving, MethodInfo terrainWrite, MethodInfo protectedByOwner)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (terrainWrite == null || terrainWrite.Name != "terraformTop" ||
                terrainWrite.DeclaringType != typeof(MapAction))
                throw new InvalidOperationException("Walls & Sieges decay terrain-write contract changed");

            int protection = -1, paint = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (input[i].opcode != OpCodes.Call) continue;
                if (protectedByLiving != null && Equals(input[i].operand, protectedByLiving))
                {
                    if (protection != -1) throw new InvalidOperationException("Multiple decay protection sites");
                    protection = i;
                }
                if (Equals(input[i].operand, terrainWrite))
                {
                    if (paint != -1) throw new InvalidOperationException("Multiple decay terrain writers");
                    paint = i;
                }
            }
            if (protection < 0 || paint <= protection + 1)
                throw new InvalidOperationException("Walls & Sieges decay skip pattern changed");

            var afterCheck = input[protection + 1];
            Label skip;
            if (Is(afterCheck, OpCodes.Brtrue, OpCodes.Brtrue_S) && afterCheck.operand is Label direct)
                skip = direct;
            else
            {
                // The loader compiler can lower the same condition via a
                // shared Boolean local before the branch; admit that exact shape.
                if (!Is(afterCheck, OpCodes.Br, OpCodes.Br_S) || !(afterCheck.operand is Label merge))
                    throw new InvalidOperationException("Unknown decay condition layout");
                var i = Resolve(input, merge);
                if (i != protection + 3 || input[protection + 2].opcode != OpCodes.Ldc_I4_1 ||
                    i + 3 >= paint || !Is(input[i], OpCodes.Stloc, OpCodes.Stloc_S) ||
                    !Is(input[i + 1], OpCodes.Ldloc, OpCodes.Ldloc_S) ||
                    !Equals(input[i].operand, input[i + 1].operand) ||
                    !Is(input[i + 2], OpCodes.Brfalse, OpCodes.Brfalse_S) ||
                    !(input[i + 2].operand is Label allowed) || Resolve(input, allowed) != i + 4 ||
                    !Is(input[i + 3], OpCodes.Br, OpCodes.Br_S) || !(input[i + 3].operand is Label next))
                    throw new InvalidOperationException("Walls & Sieges lowered decay condition drift");
                skip = next;
            }

            if (Resolve(input, skip) <= paint)
                throw new InvalidOperationException("Decay branch does not skip painting");

            return PlacementCallsite.RewriteBooleanCall(input, protectedByLiving, protectedByOwner, 1);
        }

        private static bool Is(CodeInstruction i, OpCode a, OpCode b) =>
            i.opcode == a || i.opcode == b;

        private static int Resolve(IList<CodeInstruction> input, Label label)
        {
            var index = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (!input[i].labels.Contains(label)) continue;
                if (index >= 0) throw new InvalidOperationException("Ambiguous decay continuation");
                index = i;
            }
            return index;
        }

        public static bool Protect(bool nativeProtected, CleanupDecision decision) =>
            nativeProtected || decision != CleanupDecision.Allowed;
    }
}

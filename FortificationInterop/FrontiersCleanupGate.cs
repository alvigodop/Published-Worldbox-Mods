using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Frontiers' pinned SweepRuins path. Reject before MarkOff, registry
    // removal, terrain changes, or the native crumble counter.
    public static class FrontiersCleanupGate
    {
        public static List<CodeInstruction> Prepare(IList<CodeInstruction> input,
            MethodInfo isWall, MethodInfo registryRemove, MethodInfo deny)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            var p = deny?.GetParameters();
            if (isWall == null || registryRemove == null || deny == null || !deny.IsStatic ||
                deny.ReturnType != typeof(bool) || p.Length != 1 || p[0].ParameterType != typeof(WorldTile))
                throw new InvalidOperationException("Frontiers orphan-sweep authority signature changed");

            int anchor = -1;
            for (int i = 2; i + 4 < input.Count; i++)
            {
                if (input[i].opcode != OpCodes.Call || !Equals(input[i].operand, isWall)) continue;
                if (anchor != -1) throw new InvalidOperationException("Ambiguous Frontiers orphan-sweep anchor");
                var notWall = input[i + 1];
                var removal = input[i + 3];
                var skipBranch = input[i + 4];
                if (!Local(input[i - 2]) || input[i - 1].opcode != OpCodes.Ldfld ||
                    !(input[i - 1].operand is FieldInfo top) || top.Name != "top_type" ||
                    top.DeclaringType != typeof(WorldTile) ||
                    (notWall.opcode != OpCodes.Brtrue && notWall.opcode != OpCodes.Brtrue_S) ||
                    !Local(input[i + 2]) || !Equals(input[i + 2].operand, input[i - 2].operand) ||
                    removal.opcode != OpCodes.Call || !Equals(removal.operand, registryRemove) ||
                    (skipBranch.opcode != OpCodes.Br && skipBranch.opcode != OpCodes.Br_S) ||
                    !(skipBranch.operand is Label))
                    throw new InvalidOperationException("Frontiers orphan-sweep control flow changed");
                anchor = i;
            }
            if (anchor < 0) throw new InvalidOperationException("Frontiers orphan-sweep anchor missing");

            var skip = (Label)input[anchor + 4].operand;
            var first = anchor - 2;
            var destination = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (!input[i].labels.Contains(skip)) continue;
                if (destination >= 0) throw new InvalidOperationException("Duplicate orphan-sweep continuation");
                destination = i;
            }
            if (destination <= anchor + 4)
                throw new InvalidOperationException("Frontiers orphan-sweep continuation changed");
            for (int i = first; i <= destination; i++)
                if (input[i].blocks.Count != 0)
                    throw new InvalidOperationException("Frontiers orphan-sweep crosses exception boundaries");

            var output = new List<CodeInstruction>(input.Count + 3);
            for (int i = 0; i < input.Count; i++)
            {
                if (i == first)
                {
                    output.Add(new CodeInstruction(input[i]));
                    output.Add(new CodeInstruction(OpCodes.Call, deny));
                    output.Add(new CodeInstruction(OpCodes.Brtrue, skip));
                    var original = new CodeInstruction(input[i]);
                    original.labels.Clear();
                    output.Add(original);
                    continue;
                }
                output.Add(new CodeInstruction(input[i]));
            }
            return output;
        }

        private static bool Local(CodeInstruction c) =>
            c.opcode == OpCodes.Ldloc || c.opcode == OpCodes.Ldloc_S;
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Candidate only: skips the current tile before Frontiers can fell a
    // structure or charge stock. No other Frontiers callback is changed.
    public static class FrontiersLoopGate
    {
        private static bool IsArg0(CodeInstruction c) => c.opcode == OpCodes.Ldarg_0 ||
            ((c.opcode == OpCodes.Ldarg || c.opcode == OpCodes.Ldarg_S) &&
             (c.operand is ParameterInfo p ? p.Position == 0 : c.operand != null &&
              c.operand.ToString() == "0"));
        private static bool IsLocal(CodeInstruction c) =>
            c.opcode == OpCodes.Ldloc || c.opcode == OpCodes.Ldloc_S;
        private static bool TrueBranch(CodeInstruction c) =>
            c.opcode == OpCodes.Brtrue || c.opcode == OpCodes.Brtrue_S;

        public static List<CodeInstruction> Prepare(IList<CodeInstruction> input,
            MethodInfo fell, MethodInfo deny)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            foreach (var member in new[] { fell, deny })
            {
                var p = member?.GetParameters();
                if (member == null || !member.IsStatic || member.ReturnType != typeof(bool) ||
                    p.Length != 2 || p[0].ParameterType != typeof(WorldTile) ||
                    p[1].ParameterType != typeof(City))
                    throw new InvalidOperationException("Frontiers pre-fell signature drift");
            }
            if (Equals(fell, deny)) throw new InvalidOperationException("Ownership check must be independent");

            int at = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (input[i].opcode != OpCodes.Call || !Equals(input[i].operand, fell)) continue;
                if (at != -1) throw new InvalidOperationException("Duplicate Frontiers fell site");
                at = i;
            }
            // Harmony can normalize short arguments and attach labels at the
            // tile-local load. Preserve that entry by transferring its labels
            // to the guard, but refuse to split an exception-region boundary.
            if (at < 8 || !IsLocal(input[at - 2]) || !IsArg0(input[at - 1]) ||
                input[at - 2].blocks.Count != 0 ||
                input[at - 1].labels.Count != 0 || input[at - 1].blocks.Count != 0 ||
                input[at].labels.Count != 0 || input[at].blocks.Count != 0)
                throw Changed(input, at, "tile/city load or scope differs");

            int prior = at - 3;
            while (prior >= at - 5 && input[prior].opcode == OpCodes.Nop) prior--;
            if (prior < at - 5 || !TrueBranch(input[prior]) || !(input[prior].operand is Label skip))
                throw Changed(input, at, "gate skip branch differs");

            // Verify another native rejection in this candidate loop jumps
            // to the same continuation rather than a nearby unrelated branch.
            int target = Destination(input, skip);
            int same = 0;
            // Harmony can name one native offset with several labels.
            for (int i = Math.Max(0, at - 16); i < prior; i++)
                if (TrueBranch(input[i]) && input[i].operand is Label other &&
                    Destination(input, other) == target) same++;
            if (same < 1 || target <= at || input[target].blocks.Count != 0)
                throw Changed(input, at, "wall and gate rejection continuations differ");
            for (int i = at - 2; i <= target; i++)
                if (input[i].blocks.Count != 0)
                    throw new InvalidOperationException("Frontiers skip crosses an exception boundary");

            var output = new List<CodeInstruction>(input.Count + 4);
            for (int i = 0; i < input.Count; i++)
            {
                if (i == at - 2)
                {
                    output.Add(new CodeInstruction(input[i]));
                    output.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    output.Add(new CodeInstruction(OpCodes.Call, deny));
                    output.Add(new CodeInstruction(OpCodes.Brtrue, skip));
                    var originalLoad = new CodeInstruction(input[i]);
                    originalLoad.labels.Clear();
                    output.Add(originalLoad);
                    continue;
                }
                output.Add(new CodeInstruction(input[i]));
            }
            return output;
        }
        private static int Destination(IList<CodeInstruction> input, Label label)
        {
            int target = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (!input[i].labels.Contains(label)) continue;
                if (target >= 0) throw new InvalidOperationException("Ambiguous Frontiers continuation label");
                target = i;
            }
            return target;
        }

        private static Exception Changed(IList<CodeInstruction> input, int at, string reason)
        {
            var context = new List<string>();
            for (int j = Math.Max(0, at - 9); j < Math.Min(input.Count, at + 2); ++j)
                context.Add((j-at) + ":" + input[j].opcode.Name + "(" +
                    input[j].labels.Count + "/" + input[j].blocks.Count + ")");
            return new InvalidOperationException("Frontiers tile-loop control flow changed: " + reason +
                "; normalized window " + string.Join(" ", context));
        }
    }
}

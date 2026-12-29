using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // The one safe site to try on the Walls & Sieges side is its candidate
    // rejection check inside PlaceWalls, before wall credit or city stock is spent.
    // This rewriter is inert until a separately guarded runtime fixture installs it.
    public static class PlacementCallsite
    {
        public static List<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,
            MethodInfo original, MethodInfo guarded) =>
            RewriteBooleanCall(instructions, original, guarded, 2);

        internal static List<CodeInstruction> RewriteBooleanCall(IEnumerable<CodeInstruction> instructions,
            MethodInfo original, MethodInfo guarded, int arity)
        {
            if (instructions == null) throw new ArgumentNullException(nameof(instructions));
            if (original == null || guarded == null || original == guarded || !original.IsStatic ||
                !guarded.IsStatic || original.ContainsGenericParameters || guarded.ContainsGenericParameters ||
                original.ReturnType != typeof(bool) || guarded.ReturnType != typeof(bool))
                throw new InvalidOperationException("Expected two distinct static Boolean candidate checks");
            var a = original.GetParameters();
            var b = guarded.GetParameters();
            if (a.Length != arity || b.Length != arity)
                throw new InvalidOperationException("Candidate check arity drift");
            for (int i = 0; i < arity; i++)
                if (a[i].ParameterType != b[i].ParameterType)
                    throw new InvalidOperationException("Candidate check signature drift");

            var result = new List<CodeInstruction>();
            int matches = 0;
            foreach (var ins in instructions)
            {
                if (ins == null) throw new InvalidOperationException("Malformed candidate body");
                var clone = new CodeInstruction(ins);
                if (clone.opcode == OpCodes.Call && Equals(clone.operand, original))
                {
                    clone.operand = guarded;
                    matches++;
                }
                result.Add(clone);
            }
            if (matches != 1) throw new InvalidOperationException("Candidate check must occur exactly once");
            return result;
        }

        // Preserve native rejection first, and never turn a native rejection into consent.
        public static bool Reject(bool nativeRejected, Func<bool> authorizes) =>
            nativeRejected || authorizes == null || !authorizes();
    }
}

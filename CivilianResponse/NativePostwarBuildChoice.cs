using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ai.behaviours;

namespace DivineDynasties.CivilianResponse {
    // Not self-installing. The caller must validate ownership and bind a policy
    // only after the attributed loss/peace/site recorder has been admitted.
    internal static class NativePostwarBuildChoice {
        internal static Func<City, IList<BuildOrder>, BuildOrder> SelectPreferred;
        internal static bool SelectorRewritten { get; private set; }
        internal static string SelectorStatus { get; private set; } = "not attempted";
        static readonly FieldInfo Eligible = AccessTools.DeclaredField(typeof(CityBehBuild), "_possible_buildings");
        static readonly MethodInfo ChooseHere = AccessTools.DeclaredMethod(typeof(NativePostwarBuildChoice), nameof(Choose));
        internal static MethodInfo Target => AccessTools.DeclaredMethod(typeof(CityBehBuild), "buildTick", new[]{typeof(City)});

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> input) {
            SelectorRewritten = false;
            SelectorStatus = "native method or field signature differs";
            var code = input.ToList();
            var target = Target;
            if (target == null || !target.IsStatic || target.ReturnType != typeof(bool) ||
                Eligible == null || !Eligible.IsStatic || Eligible.FieldType != typeof(List<BuildOrder>) || ChooseHere == null)
                return code;
            SelectorStatus = "expected GetRandom<BuildOrder> selector was not found";
            int position = -1;
            for (int i = 1; i < code.Count; ++i) {
                var call = code[i];
                if (call.opcode != OpCodes.Call || !(call.operand is MethodInfo method) ||
                    method.DeclaringType != typeof(ListExtensions) || method.Name != "GetRandom" ||
                    method.ReturnType != typeof(BuildOrder) || !method.IsGenericMethod ||
                    method.GetGenericArguments().Length != 1 || method.GetGenericArguments()[0] != typeof(BuildOrder))
                    continue;
                var ps = method.GetParameters();
                if (ps.Length != 1 || ps[0].ParameterType != typeof(List<BuildOrder>)) continue;
                // An incompatible transformation is not authority to rewrite a different selector.
                if (position >= 0 || code[i-1].opcode != OpCodes.Ldsfld ||
                    !Equals(code[i-1].operand, Eligible) || call.labels.Count != 0 || call.blocks.Count != 0)
                {
                    SelectorStatus = "ambiguous list source, repeated selector, or control-flow boundary";
                    return code;
                }
                position = i;
            }
            if (position < 0) return code;
            code[position] = new CodeInstruction(OpCodes.Ldarg_0);
            code.Insert(position + 1, new CodeInstruction(OpCodes.Call, ChooseHere));
            SelectorRewritten = true;
            SelectorStatus = "rewritten";
            return code;
        }

        static BuildOrder Choose(List<BuildOrder> eligible, City city) {
            var choose = SelectPreferred;
            if (choose != null && eligible != null && city != null && city.under_construction_building == null) {
                try {
                    // Choice may reference an existing order only. It does not mutate
                    // the native list, inject resources, or trigger a second placement.
                    var preferred = choose(city, eligible.AsReadOnly());
                    if (preferred != null) {
                        foreach (var order in eligible)
                            if (ReferenceEquals(order, preferred)) return order;
                    }
                } catch (Exception) {
                    // Failing closed here falls back to stock selection.
                }
            }
            return ListExtensions.GetRandom(eligible);
        }
    }
}

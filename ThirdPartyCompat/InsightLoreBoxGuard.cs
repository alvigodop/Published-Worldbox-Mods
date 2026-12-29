using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace DivineDynasties.ThirdPartyCompat
{
    /// <summary>
    /// Independently written MIT runtime guard for separately installed InsightLoreBox 0.3.5.
    /// Remaps F7 / F8 hotkeys to Alt+7 / Alt+8 via surgical IL transpilers so they do not
    /// collide with other WorldBox or mod function keys. Automatically no-ops if upstream
    /// already remapped those keys.
    /// </summary>
    internal static class InsightLoreBoxGuard
    {
        internal static int RemappedHotkeys { get; private set; }
        private static readonly MethodInfo GetKeyDownMethod =
            AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) });

        internal static void TryBind(Harmony harmony)
        {
            RemappedHotkeys = 0;
            try
            {
                var hudType = AccessTools.TypeByName("InsightLore.Hud");
                var perfType = AccessTools.TypeByName("InsightLore.PerformanceManager");
                if (hudType == null && perfType == null) return;

                if (hudType != null)
                {
                    var hudUpdate = AccessTools.DeclaredMethod(hudType, "Update", Type.EmptyTypes);
                    if (hudUpdate != null)
                        harmony.Patch(hudUpdate, transpiler: new HarmonyMethod(typeof(InsightLoreBoxGuard), nameof(TranspileHudUpdate)));
                }

                if (perfType != null)
                {
                    var perfUpdate = AccessTools.DeclaredMethod(perfType, "Update", Type.EmptyTypes);
                    if (perfUpdate != null)
                        harmony.Patch(perfUpdate, transpiler: new HarmonyMethod(typeof(InsightLoreBoxGuard), nameof(TranspilePerfUpdate)));
                }

                if (RemappedHotkeys > 0)
                    Debug.Log("[ThirdPartyCompat] InsightLoreBox hotkeys remapped F7/F8 -> Alt+7/Alt+8 (" + RemappedHotkeys + " sites).");
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] InsightLoreBox guard skipped: " + error.Message);
            }
        }

        internal static bool IsAltSevenDown()
        {
            return (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(KeyCode.Alpha7);
        }

        internal static bool IsAltEightDown()
        {
            return (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(KeyCode.Alpha8);
        }

        private static IEnumerable<CodeInstruction> TranspileHudUpdate(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceKeyDown(instructions, (int)KeyCode.F8,
                AccessTools.Method(typeof(InsightLoreBoxGuard), nameof(IsAltEightDown)));
        }

        private static IEnumerable<CodeInstruction> TranspilePerfUpdate(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceKeyDown(instructions, (int)KeyCode.F7,
                AccessTools.Method(typeof(InsightLoreBoxGuard), nameof(IsAltSevenDown)));
        }

        private static IEnumerable<CodeInstruction> ReplaceKeyDown(
            IEnumerable<CodeInstruction> instructions, int keyCodeValue, MethodInfo replacement)
        {
            var code = instructions.ToList();
            if (GetKeyDownMethod == null || replacement == null) return code;
            for (int i = 0; i + 1 < code.Count; i++)
            {
                if (IsIntConstant(code[i], keyCodeValue) && code[i + 1].Calls(GetKeyDownMethod))
                {
                    var call = new CodeInstruction(OpCodes.Call, replacement);
                    call.labels.AddRange(code[i].labels);
                    call.blocks.AddRange(code[i].blocks);
                    code[i] = call;
                    var nop = new CodeInstruction(OpCodes.Nop);
                    nop.labels.AddRange(code[i + 1].labels);
                    nop.blocks.AddRange(code[i + 1].blocks);
                    code[i + 1] = nop;
                    RemappedHotkeys++;
                }
            }
            return code;
        }

        private static bool IsIntConstant(CodeInstruction instr, int expected)
        {
            if (instr == null) return false;
            if (instr.opcode == OpCodes.Ldc_I4 && instr.operand is int i) return i == expected;
            if (instr.opcode == OpCodes.Ldc_I4_S && instr.operand is sbyte sb) return sb == expected;
            return false;
        }
    }
}

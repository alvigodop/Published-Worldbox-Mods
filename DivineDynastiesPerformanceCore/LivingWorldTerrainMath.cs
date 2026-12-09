using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DivineDynasties.PerformanceCore
{
    internal static class LivingWorldTerrainMath
    {
        const string Owner = "driftai.worldbox.livingworld.terrain-math";
        static readonly Guid QualifiedModule = new Guid("b27e7475-8bc2-46e2-9a43-c93b46d34799");
        [ThreadStatic] static Grid climateGrid;
        [ThreadStatic] static Grid heatGrid;
        [ThreadStatic] static bool hasCosine;
        [ThreadStatic] static double cosineInput;
        [ThreadStatic] static double cosineValue;

        internal static MethodInfo Find(string type, string name)
        {
            var targetType = AccessTools.TypeByName("LivingWorld.Simulation." + type);
            if (targetType == null || targetType.Module.ModuleVersionId != QualifiedModule)
                throw new InvalidOperationException("Living World module does not match the qualified v1.1.0.");
            return AccessTools.DeclaredMethod(targetType, name)
                ?? throw new MissingMethodException(targetType.FullName, name);
        }

        internal static int ActivePatchCount()
        {
            return new[] { Find("ClimateSystem", "Interpolate"), Find("HeatSystem", "TileHeat"),
                Find("ClimateSystem", "SeasonalTemperature"), Find("TerrainSweep", "UpdateIce") }
                .Count(target => Harmony.GetPatchInfo(target)?.Transpilers.Any(p => p.owner == Owner) == true);
        }

        internal static bool SetEnabled(bool enabled)
        {
            var targets = new[]
            {
                (Find("ClimateSystem", "Interpolate"), nameof(PatchGrid)),
                (Find("HeatSystem", "TileHeat"), nameof(PatchGrid)),
                (Find("ClimateSystem", "SeasonalTemperature"), nameof(PatchCosine)),
                (Find("TerrainSweep", "UpdateIce"), nameof(PatchIceEligibility)),
            };
            var harmony = new Harmony(Owner);
            var changes = new List<MethodInfo>();
            try
            {
                foreach (var (target, name) in targets)
                {
                    var info = Harmony.GetPatchInfo(target);
                    bool present = info?.Transpilers.Any(p => p.owner == Owner) ?? false;
                    if (enabled == present) continue;
                    if (enabled)
                    {
                        if (info?.Owners.Any() == true)
                            throw new InvalidOperationException("Another owner already patches " + target.Name);
                        changes.Add(target);
                        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(LivingWorldTerrainMath), name));
                    }
                    else harmony.Unpatch(target, HarmonyPatchType.Transpiler, Owner);
                }
                return enabled;
            }
            catch
            {
                foreach (var target in changes)
                    harmony.Unpatch(target, HarmonyPatchType.Transpiler, Owner);
                throw;
            }
        }

        static IEnumerable<CodeInstruction> PatchGrid(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod, ILGenerator generator)
        {
            var code = instructions.ToList();
            bool heat = __originalMethod.Name == "TileHeat";
            var state = __originalMethod.GetParameters()[0].ParameterType;
            var width = AccessTools.DeclaredField(state, "Width");
            var columns = heat ? AccessTools.DeclaredField(__originalMethod.DeclaringType, "_blocksWide")
                : AccessTools.DeclaredField(state, "ClimateWidth");
            var rows = heat ? AccessTools.DeclaredField(__originalMethod.DeclaringType, "_blocksHigh")
                : AccessTools.DeclaredField(state, "ClimateHeight");
            int expectedBytes = heat ? 317 : 296;
            int start = code.FindIndex(instruction => instruction.opcode == OpCodes.Rem) - 3;
            int last = code.FindIndex(i => i.opcode == OpCodes.Stloc_S &&
                i.operand is LocalBuilder local && local.LocalIndex == 7);
            if (__originalMethod.GetMethodBody().GetILAsByteArray().Length != expectedBytes ||
                start != (heat ? 4 : 0) || last <= start || width == null || columns == null || rows == null ||
                code[start + 1].opcode != OpCodes.Ldarg_0 || !code[start + 2].LoadsField(width) ||
                code.Skip(start + 1).Take(last - start).Any(i => i.labels.Count != 0 || i.blocks.Count != 0))
                throw new InvalidOperationException("Unexpected Living World grid sampler shape.");

            var first = new CodeInstruction(heat ? OpCodes.Ldarg_1 : OpCodes.Ldarg_2);
            first.labels.AddRange(code[start].labels);
            first.blocks.AddRange(code[start].blocks);
            var replacement = code.Take(start).ToList();
            replacement.Add(first);
            replacement.Add(new CodeInstruction(OpCodes.Ldarg_0));
            replacement.Add(new CodeInstruction(OpCodes.Ldfld, width));
            if (!heat) replacement.Add(new CodeInstruction(OpCodes.Ldarg_0));
            replacement.Add(new CodeInstruction(heat ? OpCodes.Ldsfld : OpCodes.Ldfld, columns));
            if (!heat) replacement.Add(new CodeInstruction(OpCodes.Ldarg_0));
            replacement.Add(new CodeInstruction(heat ? OpCodes.Ldsfld : OpCodes.Ldfld, rows));
            replacement.Add(heat ? new CodeInstruction(OpCodes.Ldc_I4_4) : new CodeInstruction(OpCodes.Ldc_I4, 16));
            replacement.Add(new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(LivingWorldTerrainMath), nameof(Coordinates))));

            var coordinates = generator.DeclareLocal(typeof(CoordinatePair));
            replacement.Add(new CodeInstruction(OpCodes.Stloc, coordinates));
            var fields = new[] { nameof(CoordinatePair.Left), nameof(CoordinatePair.Top),
                nameof(CoordinatePair.Right), nameof(CoordinatePair.Bottom),
                nameof(CoordinatePair.XWeight), nameof(CoordinatePair.YWeight) };
            for (int i = 0; i < fields.Length; i++)
            {
                replacement.Add(new CodeInstruction(OpCodes.Ldloca, coordinates));
                replacement.Add(new CodeInstruction(OpCodes.Ldfld, AccessTools.DeclaredField(typeof(CoordinatePair), fields[i])));
                int slot = i + 2;
                replacement.Add(slot == 2 ? new CodeInstruction(OpCodes.Stloc_2)
                    : slot == 3 ? new CodeInstruction(OpCodes.Stloc_3)
                    : new CodeInstruction(OpCodes.Stloc, code.Skip(start).Take(last - start + 1)
                        .Single(inst => inst.opcode == OpCodes.Stloc_S && inst.operand is LocalBuilder loc && loc.LocalIndex == slot).operand));
            }
            // Keep the vendor's exact evaluation order and intermediate rounding.
            replacement.AddRange(code.Skip(last + 1));
            return replacement;
        }

        static IEnumerable<CodeInstruction> PatchIceEligibility(IEnumerable<CodeInstruction> instructions,
                MethodBase __originalMethod, ILGenerator generator)
        {
            var code = instructions.ToList();
            MethodInfo temporary = AccessTools.DeclaredMethod(typeof(WorldTile), nameof(WorldTile.isTemporaryFrozen));
            MethodInfo freezable = AccessTools.DeclaredMethod(typeof(WorldTile), nameof(WorldTile.canBeFrozen));
            var dependencies = new[] { temporary, freezable,
                AccessTools.DeclaredMethod(typeof(WorldTile), "isFrozen"),
                AccessTools.PropertyGetter(typeof(WorldTile), "Type"),
                Find("ClimateSystem", "TileTemperatureNow"), Find("ClimateSystem", "TileTemperature"),
                Find("ClimateSystem", "SeasonsActive") };
            if (__originalMethod.GetMethodBody().GetILAsByteArray().Length != 180 ||
                code[0].opcode != OpCodes.Ldarg_0 || code[1].opcode != OpCodes.Ldarg_1 ||
                !code[2].Calls(dependencies[4]) ||
                dependencies.Any(method => method == null || Harmony.GetPatchInfo(method)?.Owners.Any() == true))
                throw new InvalidOperationException("Unsupported Living World ice eligibility path.");

            Label evaluate = generator.DefineLabel();
            code[0].labels.Add(evaluate);
            var prefix = new[] {
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Callvirt, temporary),
                new CodeInstruction(OpCodes.Brtrue, evaluate),
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Callvirt, freezable),
                new CodeInstruction(OpCodes.Brtrue, evaluate),
                new CodeInstruction(OpCodes.Ret)
            };
            return prefix.Concat(code);
        }

        static IEnumerable<CodeInstruction> PatchCosine(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var mathCos = AccessTools.Method(typeof(Math), nameof(Math.Cos), new[] { typeof(double) });
            int call = code.FindIndex(i => i.Calls(mathCos));
            if (call < 3 || code.Count(i => i.Calls(mathCos)) != 1 ||
                code[call - 3].opcode != OpCodes.Ldc_R8 ||
                !(code[call - 3].operand is double turn) || turn != 2d * Math.PI ||
                !(code[call - 2].operand is MethodInfo fraction) || fraction.Name != "YearFraction" ||
                code[call - 1].opcode != OpCodes.Mul ||
                code.Skip(call - 2).Take(3).Any(i => i.labels.Count != 0 || i.blocks.Count != 0))
                throw new InvalidOperationException("Unexpected Living World seasonal phase shape.");

            code[call - 3].opcode = OpCodes.Call;
            code[call - 3].operand = AccessTools.DeclaredMethod(typeof(LivingWorldTerrainMath), nameof(Cosine));
            code.RemoveRange(call - 2, 3);
            return code;
        }

        static double Cosine()
        {
            double worldTime = World.world.getCurWorldTime();
            if (!hasCosine || cosineInput != worldTime)
            {
                double years = worldTime / 60d;
                cosineValue = Math.Cos(2d * Math.PI * (years - Math.Floor(years)));
                cosineInput = worldTime;
                hasCosine = true;
            }
            return cosineValue;
        }

        static CoordinatePair Coordinates(int index, int width, int columns, int rows, int cellSize)
        {
            int y = index / width;
            int x = index - y * width;
            ref Grid cache = ref (cellSize == 16 ? ref climateGrid : ref heatGrid);
            if (cache == null || cache.Width != width || cache.Columns != columns || cache.Rows != rows)
                cache = new Grid(width, columns, rows, cellSize);
            Axis horizontal = (uint)x < (uint)cache.X.Length ? cache.X[x] : new Axis(x, columns, cellSize);
            Axis vertical = (uint)y < (uint)cache.Y.Length ? cache.Y[y] : new Axis(y, rows, cellSize);
            return new CoordinatePair
            {
                Left = horizontal.First, Right = horizontal.Second, XWeight = horizontal.Weight,
                Top = vertical.First, Bottom = vertical.Second, YWeight = vertical.Weight
            };
        }

        struct CoordinatePair
        {
            internal int Left, Right, Top, Bottom;
            internal float XWeight, YWeight;
        }

        sealed class Grid
        {
            internal readonly int Width, Columns, Rows;
            internal readonly Axis[] X, Y;

            internal Grid(int width, int columns, int rows, int size)
            {
                Width = width;
                Columns = columns;
                Rows = rows;
                X = new Axis[width];
                Y = new Axis[checked(rows * size)];
                for (int x = 0; x < X.Length; x++) X[x] = new Axis(x, columns, size);
                for (int y = 0; y < Y.Length; y++) Y[y] = new Axis(y, rows, size);
            }
        }

        readonly struct Axis
        {
            internal readonly int First, Second;
            internal readonly float Weight;

            internal Axis(int coordinate, int cells, int size)
            {
                float position = (coordinate + 0.5f) / size - 0.5f;
                int lower = Math.Max(0, Math.Min(cells - 1, (int)Math.Floor(position)));
                First = lower;
                Second = Math.Min(cells - 1, lower + 1);
                Weight = Math.Max(0f, Math.Min(1f, position - lower));
            }
        }
    }
}

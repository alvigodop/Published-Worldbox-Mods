using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Resolves a candidate rewrite without patching a process or invoking its builder.
    public static class NativeWallsPlacement
    {
        public static List<CodeInstruction> Prepare(Assembly provider, MethodInfo candidateGuard)
        {
            var walls = provider?.GetType("HelloWorld.WallBuilder", false);
            if (walls == null) throw new InvalidOperationException("Walls & Sieges builder type missing");
            var original = AccessTools.DeclaredMethod(walls, "InsideOtherRing",
                new[] { typeof(WorldTile), typeof(City) });
            MethodInfo placement = null;
            foreach (var m in walls.GetMethods(BindingFlags.Static | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.Name != "PlaceWalls") continue;
                if (placement != null) throw new InvalidOperationException("Ambiguous PlaceWalls");
                placement = m;
            }

            var p = placement?.GetParameters();
            if (original == null || placement == null || placement.ReturnType != typeof(void) ||
                p.Length != 4 || p[0].ParameterType != typeof(City) ||
                p[1].ParameterType.Name != "CityState" || p[2].ParameterType.Name != "WallStyle" ||
                p[3].ParameterType != typeof(bool))
                throw new InvalidOperationException("Walls & Sieges placement contract changed");

            ILGenerator generator;
            var instructions = PatchProcessor.GetOriginalInstructions(placement, out generator);
            // A new runtime version must be reviewed for order and side effects even
            // if these method shapes still match. Never treat this as version admission.
            return PlacementCallsite.Rewrite(instructions, original, candidateGuard);
        }
    }
}

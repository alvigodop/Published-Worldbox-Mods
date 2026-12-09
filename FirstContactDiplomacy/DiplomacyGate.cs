using System;
using System.Reflection;
using HarmonyLib;

namespace DivineDynasties.FirstContact
{
    public sealed partial class Main
    {
        static MethodInfo RequireInstance(Type type, string name, Type result, params Type[] parameters)
        {
            var method = AccessTools.Method(type, name, parameters);
            if (method == null || method.IsStatic || method.ReturnType != result)
                throw new InvalidOperationException("Unsupported First Contact contract: " + type.Name + "::" + name);
            return method;
        }

        [ThreadStatic] static Tuple<Kingdom, Kingdom> independence;

        static void BeginIndependence(Kingdom __0, Kingdom __1, out Tuple<Kingdom, Kingdom> __state)
        {
            __state = independence;
            independence = null;
            if (!ActiveWorld() || !Civilization(__0) || !Civilization(__1) || __0 == __1) return;
            // Capture the existing internal relationship before Diplomacy Overhaul clears it.
            __0.data.get("vd_overlord_id", out long id, -1L);
            if (id == __1.getID()) independence = Tuple.Create(__0, __1);
        }

        static void EndIndependence(Tuple<Kingdom, Kingdom> __state) => independence = __state;

        static void InstallDiplomacyBoundaries(Harmony harmony)
        {
            var directWar = RequireInstance(typeof(DiplomacyManager), "startWar", typeof(War),
                typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool));
            var totalWar = RequireInstance(typeof(DiplomacyManager), "startTotalWar", typeof(War),
                typeof(Kingdom), typeof(WarTypeAsset));
            var forceAlliance = RequireInstance(typeof(AllianceManager), "forceAlliance", typeof(bool),
                typeof(Kingdom), typeof(Kingdom));
            var canJoin = RequireInstance(typeof(Alliance), "canJoin", typeof(bool), typeof(Kingdom));
            var join = RequireInstance(typeof(Alliance), "join", typeof(bool), typeof(Kingdom), typeof(bool), typeof(bool));

            // Authorize before the native caller logs, mutates politics, or assumes creation returned a live object.
            // The vanilla founding plot gets its required pair from the already-filtered getAllianceTarget.
            var guard = Hook(nameof(BeforeWar)); guard.priority = Priority.First;
            harmony.Patch(directWar, prefix: guard);
            guard = Hook(nameof(BeforeTotalWar)); guard.priority = Priority.First;
            harmony.Patch(totalWar, prefix: guard);
            guard = Hook(nameof(BeforeForcedAlliance)); guard.priority = Priority.First;
            harmony.Patch(forceAlliance, prefix: guard);
            guard = Hook(nameof(BeforeAllianceEligibility)); guard.priority = Priority.First;
            harmony.Patch(canJoin, prefix: guard);
            guard = Hook(nameof(BeforeAllianceEligibility)); guard.priority = Priority.First;
            harmony.Patch(join, prefix: guard);
            var independenceType = AccessTools.TypeByName("DiplomacyOverhaul.Independence");
            if (independenceType != null)
            {
                var entry = AccessTools.Method(independenceType, "StartWar", new[] { typeof(Kingdom), typeof(Kingdom) });
                if (entry == null || !entry.IsStatic || entry.ReturnType != typeof(War))
                    throw new InvalidOperationException("Unsupported Diplomacy Overhaul independence contract.");
                harmony.Patch(entry, prefix: Hook(nameof(BeginIndependence)), finalizer: Hook(nameof(EndIndependence)));
            }
        }

        static bool PairAllowed(Kingdom first, Kingdom second) =>
            !Civilization(first) || !Civilization(second) || first == second || Knows(first, second);

        static bool CanAdd(Alliance alliance, Kingdom joining)
        {
            if (alliance == null || !Civilization(joining) || alliance.hasKingdom(joining)) return true;
            foreach (var member in alliance.kingdoms_hashset)
                if (!PairAllowed(joining, member)) return false;
            return true;
        }

        static bool BeforeAllianceEligibility(Alliance __instance, Kingdom __0, ref bool __result)
        {
            if (!ActiveWorld() || CanAdd(__instance, __0)) return true;
            __result = false;
            return false;
        }

        static bool BeforeForcedAlliance(Kingdom __0, Kingdom __1, ref bool __result)
        {
            if (!ActiveWorld() || (PairAllowed(__0, __1) &&
                    CanAdd(__0?.getAlliance(), __1) && CanAdd(__1?.getAlliance(), __0))) return true;
            __result = false;
            return false;
        }

        static bool BeforeWar(Kingdom __0, Kingdom __1, WarTypeAsset __2, ref War __result)
        {
            // A native rebellion is internal to a polity, not foreign discovery. It does not write contact.
            // Total war has a separate boundary because its caller does not supply a defender.
            if (!ActiveWorld() || __2 == null || __2.rebellion || __2.total_war || PairAllowed(__0, __1) ||
                (independence != null && independence.Item1 == __0 && independence.Item2 == __1))
                return true;
            __result = null;
            return false;
        }

        static bool BeforeTotalWar(Kingdom __0, ref War __result)
        {
            if (!ActiveWorld() || !Civilization(__0)) return true;
            foreach (var peer in World.world.kingdoms.list)
                if (!PairAllowed(__0, peer))
                {
                    __result = null;
                    return false;
                }
            return true;
        }
    }
}
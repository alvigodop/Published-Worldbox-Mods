using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DivineDynasties.ThirdPartyCompat
{
    /// <summary>
    /// Independently written MIT runtime guard for separately installed Topic of Love 1.3.0.
    /// Preserves native non-genealogy births, missing/dead parent fallbacks, non-adoptive births,
    /// and native sapient city housing limits without redistributing any Topic of Love code.
    /// </summary>
    internal static class TopicOfLoveGuard
    {
        internal static int ActivePatchCount { get; private set; }
        private static readonly FieldInfo ActorDataField = AccessTools.Field(typeof(Actor), "data");
        private static MethodInfo _metaLimitsMethod;

        private static ActorData GetActorData(Actor actor)
        {
            return actor == null || ActorDataField == null ? null : ActorDataField.GetValue(actor) as ActorData;
        }

        internal static void TryBind(Harmony harmony)
        {
            ActivePatchCount = 0;
            try
            {
                var babyMakerPatch = AccessTools.TypeByName("Topic_of_Love.Mian.Patches.BabyMakerPatch");
                var cfbfsrPatch = AccessTools.TypeByName("Topic_of_Love.Mian.Patches.BehCFBFSRPatch");
                if (babyMakerPatch == null && cfbfsrPatch == null) return;

                _metaLimitsMethod = AccessTools.Method(typeof(BabyHelper), "isMetaLimitsReached", new[] { typeof(Actor) });

                if (babyMakerPatch != null)
                {
                    var fromPreg = babyMakerPatch.GetNestedType("MakeBabyFromPregnancyPatch", BindingFlags.Public | BindingFlags.NonPublic);
                    var fromPregPrefix = fromPreg == null ? null : AccessTools.Method(fromPreg, "Prefix", new[] { typeof(Actor) });
                    if (fromPregPrefix != null)
                    {
                        harmony.Patch(fromPregPrefix, prefix: new HarmonyMethod(typeof(TopicOfLoveGuard), nameof(GuardFromPregnancyPrefix)));
                        ActivePatchCount++;
                    }

                    var makeBaby = babyMakerPatch.GetNestedType("MakeBabyPatch", BindingFlags.Public | BindingFlags.NonPublic);
                    if (makeBaby != null)
                    {
                        var makePrefix = AccessTools.Method(makeBaby, "Prefix");
                        if (makePrefix != null)
                        {
                            harmony.Patch(makePrefix, prefix: new HarmonyMethod(typeof(TopicOfLoveGuard), nameof(GuardMakeBabyPrefix)));
                            ActivePatchCount++;
                        }
                        var makePostfix = AccessTools.Method(makeBaby, "Postfix", new[] { typeof(Actor) });
                        if (makePostfix != null)
                        {
                            harmony.Patch(makePostfix, prefix: new HarmonyMethod(typeof(TopicOfLoveGuard), nameof(GuardMakeBabyPostfix)));
                            ActivePatchCount++;
                        }
                    }
                }

                if (cfbfsrPatch != null)
                {
                    var checkBabies = AccessTools.Method(cfbfsrPatch, "CheckForBabiesPrefix");
                    if (checkBabies != null)
                    {
                        harmony.Patch(checkBabies, prefix: new HarmonyMethod(typeof(TopicOfLoveGuard), nameof(GuardCheckForBabiesPrefix)));
                        ActivePatchCount++;
                    }
                }

                if (ActivePatchCount > 0)
                    Debug.Log("[ThirdPartyCompat] Topic of Love build-719 birth & housing guard bound (" + ActivePatchCount + " hooks).");
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] Topic of Love guard skipped: " + error.Message);
            }
        }

        private static bool GuardFromPregnancyPrefix(Actor __0, ref bool __result)
        {
            var data = GetActorData(__0);
            if (__0 == null || data == null || __0.asset == null || !__0.asset.inspect_genealogy)
            {
                __result = true;
                return false;
            }
            long otherParentId;
            data.get("otherParent", out otherParentId);
            if (otherParentId <= 0)
            {
                __result = true;
                return false;
            }
            var other = World.world == null || World.world.units == null ? null : World.world.units.get(otherParentId);
            if (other == null || !other.isAlive())
            {
                data.removeLong("otherParent");
                __result = true;
                return false;
            }
            return true;
        }

        private static bool GuardMakeBabyPrefix(Actor __0, bool __3, ref bool __result)
        {
            // Preserve native births unless Topic of Love explicitly recorded a live adoption parent.
            var data = GetActorData(__0);
            if (__0 == null || data == null || __0.asset == null || !__0.asset.inspect_genealogy || __3)
            {
                __result = true;
                return false;
            }
            long adoptiveParentId;
            data.get("familyParentA", out adoptiveParentId, 0L);
            var adoptive = adoptiveParentId <= 0 || World.world == null || World.world.units == null
                ? null : World.world.units.get(adoptiveParentId);
            if (adoptive == null || !adoptive.isAlive())
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static bool GuardMakeBabyPostfix(Actor __0)
        {
            return __0 != null && __0.asset != null && __0.asset.inspect_genealogy;
        }

        private static bool GuardCheckForBabiesPrefix(Actor __0, ref bool __result)
        {
            if (__0 != null && __0.isSapient() && __0.hasCity() && IsMetaLimitsReached(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        private static bool IsMetaLimitsReached(Actor actor)
        {
            if (_metaLimitsMethod == null || actor == null) return false;
            try { return (bool)_metaLimitsMethod.Invoke(null, new object[] { actor }); }
            catch { return false; }
        }
    }
}

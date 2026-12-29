using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;

namespace DivineDynasties.CivilianResponse
{
    public sealed class CivilianResponseMod : BasicMod<CivilianResponseMod>
    {
        private const string Owner = "driftai.worldbox.civilian-response";
        private const string FireDecision = "put_out_fire";
        private static bool fireEnabled;
        private static bool readingEnabled;
        private static DecisionAsset bound;
        private static DecisionActionWeight installedWeight;

        protected override void OnModLoad()
        {
            var config = GetConfig();
            fireEnabled = Enabled(config, "ConcurrentFirePriority");
            readingEnabled = Enabled(config, "ThresholdReadingAccess");
            if (Enabled(config, "PostwarRecoveryPreference"))
            {
                if (NativePostwarRecovery.Bind(new Harmony(Owner + ".postwar-recovery")))
                    LogInfo("[CivilianResponse] Native postwar recovery preference active.");
                else
                    LogInfo("[CivilianResponse] Postwar recovery declined; stock construction remains active. " + NativePostwarRecovery.BindingStatus);
            }
            if (Enabled(config, "CivicWorkExperience"))
                LogInfo("[CivilianResponse] Native civic work XP: " +
                    NativeCivicWorkExperience.Bind(new Harmony(Owner + ".civic-work-xp")));
            if (Enabled(config, "CareerEducation"))
                LogInfo("[CivilianResponse] Career education & reading progression: " +
                    (CareerEducation.Bind(new Harmony(Owner + ".career-education")) ? "active" : "stock"));
            bool royalMerit = Enabled(config, "RoyalBloodlineMerit");
            bool captainMerit = Enabled(config, "MilitaryCaptainMerit");
            if (royalMerit || captainMerit)
            {
                DynasticLeadershipHooks.Install(new Harmony(Owner + ".leadership"), royalMerit, captainMerit);
                LogInfo("[CivilianResponse] Leadership merit active: royal=" + royalMerit + ", captain=" + captainMerit);
            }
            if (Enabled(config, "MilitarySociety"))
            {
                MilitarySocietyHooks.Install(new Harmony(Owner + ".military-society"));
                LogInfo("[CivilianResponse] Military society active: morale, tactical wounded retreat, desertion, and veteran progression.");
            }
            if (Enabled(config, "WildlifeEcology"))
            {
                WildlifeEcologyHooks.Install(new Harmony(Owner + ".wildlife-ecology"));
                LogInfo("[CivilianResponse] Wildlife ecology active: carrying capacity, predator/prey balance, and biodiversity restraint.");
            }
            if (!fireEnabled && !readingEnabled)
                return;

            MethodInfo link = AccessTools.DeclaredMethod(typeof(DecisionsLibrary), "linkAssets", Type.EmptyTypes);
            if (link == null || link.IsStatic || link.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported native civilian decision link.");

            new Harmony(Owner).Patch(link, postfix: new HarmonyMethod(
                typeof(CivilianResponseMod), nameof(AfterNativeLink)) { priority = Priority.Last });

            // Also covers loader orders where asset linking preceded mod load.
            TryBind(AssetManager.decisions_library);
        }

        private static bool Enabled(ModConfig config, string key)
        {
            try
            {
                var group = config?["Civilian"];
                return group != null && group.TryGetValue(key, out ModConfigItem item) && item.BoolVal;
            }
            catch (KeyNotFoundException)
            {
                // A missing legacy group cannot disable another deployed mod
                // by making this addon fail load.
                return false;
            }
        }

        private static void AfterNativeLink(DecisionsLibrary __instance)
        {
            TryBind(__instance);
        }

        private static void TryBind(DecisionsLibrary library)
        {
            if (library == null)
                return;

            if (readingEnabled && NativeReadingAccess.Bind(library))
                LogInfo("[CivilianResponse] Native reading eligibility extended for compatible book collections.");
            if (!fireEnabled)
                return;

            // Native lookup may not be populated yet when the mod loads. This
            // scans only the asset catalogue at initialization, not actors.
            DecisionAsset fire = null;
            foreach (DecisionAsset candidate in library.list)
            {
                if (candidate == null || candidate.id != FireDecision)
                    continue;
                if (fire != null)
                    return; // Ambiguous registry: do not select an arbitrary asset.
                fire = candidate;
            }

            if (fire == null || (ReferenceEquals(fire, bound) && fire.weight_calculate_custom == installedWeight))
                return;

            // Build 719 assigns the native launch check on this standard asset,
            // but has no custom fire weighting. Respect later mods claiming it.
            Type checkOwner = fire.action_check_launch?.Method.DeclaringType;
            if (checkOwner?.DeclaringType != typeof(DecisionsLibrary) ||
                fire.has_weight_custom || fire.weight_calculate_custom != null)
                return;

            installedWeight = actor =>
            {
                var city = actor?.city;
                int count = city == null ? 0 : city.tasks.fire;
                return FirePriority.Apply(fire.weight, count);
            };
            bound = fire;
            fire.weight_calculate_custom = installedWeight;
            fire.has_weight_custom = true;
            LogInfo("[CivilianResponse] Native concurrent-fire weighting active; launch eligibility unchanged.");
        }
    }
}

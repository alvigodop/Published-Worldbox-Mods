using System;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.ProductiveWorkXp
{
    public sealed class Main : BasicMod<Main>
    {
        internal const string HarmonyId = "driftai.worldbox.productive-work-xp";
        internal static int JobXpAmount = 5;
        internal static bool BuilderCompletionXpEnabled;
        internal static bool PatchesActive { get; private set; }

        private Harmony _harmony;

        protected override void OnModLoad()
        {
            try
            {
                var cfg = GetConfig();
                if (cfg != null && cfg["Default"] != null)
                {
                    var group = cfg["Default"];
                    if (group["JobXpAmount"] != null)
                        OnJobXpAmountChanged(group["JobXpAmount"].IntVal);
                    if (group["BuilderCompletionXpEnabled"] != null)
                        OnBuilderCompletionXpChanged(group["BuilderCompletionXpEnabled"].BoolVal);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ProductiveWorkXp] Config load fallback: " + error.Message);
            }

            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.CreateClassProcessor(typeof(PatchProductiveExtraction)).Patch();
                _harmony.CreateClassProcessor(typeof(PatchBuilderCompletionXp)).Patch();
                PatchesActive = true;
                Debug.Log("[ProductiveWorkXp] Active (JobXpAmount=" + JobXpAmount +
                    ", BuilderCompletionXp=" + BuilderCompletionXpEnabled + ").");
            }
            catch (Exception error)
            {
                _harmony?.UnpatchSelf();
                _harmony = null;
                PatchesActive = false;
                Debug.LogWarning("[ProductiveWorkXp] Disabled: " + error.Message);
            }
        }

        public static void OnJobXpAmountChanged(int value)
        {
            JobXpAmount = Math.Max(0, Math.Min(20, value));
        }

        public static void OnBuilderCompletionXpChanged(bool value)
        {
            BuilderCompletionXpEnabled = value;
        }
    }
}

using System;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.ThirdPartyCompat
{
    public sealed class Main : BasicMod<Main>
    {
        internal const string HarmonyId = "driftai.worldbox.third-party-compat";
        internal static bool GuardTopicOfLove = true;
        internal static bool GuardInsightLoreBoxHotkeys = true;
        internal static bool GuardChronicleSaves = true;

        private Harmony _harmony;

        protected override void OnModLoad()
        {
            try
            {
                var cfg = GetConfig();
                if (cfg != null && cfg["Default"] != null)
                {
                    var group = cfg["Default"];
                    if (group["GuardTopicOfLove"] != null)
                        GuardTopicOfLove = group["GuardTopicOfLove"].BoolVal;
                    if (group["GuardInsightLoreBoxHotkeys"] != null)
                        GuardInsightLoreBoxHotkeys = group["GuardInsightLoreBoxHotkeys"].BoolVal;
                    if (group["GuardChronicleSaves"] != null)
                        GuardChronicleSaves = group["GuardChronicleSaves"].BoolVal;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] Config fallback: " + error.Message);
            }
        }

        public override void PostInit()
        {
            base.PostInit();
            _harmony = new Harmony(HarmonyId);

            if (GuardTopicOfLove)
                TopicOfLoveGuard.TryBind(_harmony);
            if (GuardInsightLoreBoxHotkeys)
                InsightLoreBoxGuard.TryBind(_harmony);
            if (GuardChronicleSaves)
                ChronicleGuard.TryBind(_harmony);

            Debug.Log("[ThirdPartyCompat] Ready (TopicOfLove=" + TopicOfLoveGuard.ActivePatchCount +
                ", InsightLoreBox=" + InsightLoreBoxGuard.RemappedHotkeys +
                ", Chronicle=" + ChronicleGuard.ActivePatchCount + ").");
        }

        public static void OnGuardTopicOfLoveChanged(bool value) { GuardTopicOfLove = value; }
        public static void OnGuardInsightLoreBoxChanged(bool value) { GuardInsightLoreBoxHotkeys = value; }
        public static void OnGuardChronicleChanged(bool value) { GuardChronicleSaves = value; }
    }
}

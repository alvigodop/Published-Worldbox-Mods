using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.PerformanceCore
{
    public sealed class Main : BasicMod<Main>
    {
        public override void PostInit()
        {
            base.PostInit();
            if (Environment.GetEnvironmentVariable("WORLDBOX_PERFORMANCE_TERRAIN") == "0")
            {
                Debug.Log("[Performance Core] Living World terrain disabled by launch setting.");
                return;
            }
            try
            {
                LivingWorldTerrainMath.SetEnabled(true);
                Debug.Log("[Performance Core] Living World terrain active with "
                    + LivingWorldTerrainMath.ActivePatchCount() + " verified patches.");
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Performance Core] Living World terrain unavailable: " + error.Message);
            }
        }

        protected override void OnModLoad() { }
    }
}

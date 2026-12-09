using System;
using NeoModLoader.api;
using UnityEngine;

namespace WorldBoxFrameRateProfile
{
    public sealed class Main : BasicMod<Main>
    {
        protected override void OnModLoad()
        {
            if (Environment.GetEnvironmentVariable("WORLDBOX_COMPANION_FPS") != "120")
                return;

            gameObject.AddComponent<FrameCapSession>();
            LogInfo("120 FPS profile enabled for this launch.");
        }
    }

    public sealed class FrameCapSession : MonoBehaviour
    {
        const int Cap = 120;
        int previousCap;

        void OnEnable()
        {
            previousCap = Application.targetFrameRate;
            Application.targetFrameRate = Cap;
        }

        void Update()
        {
            if (Application.targetFrameRate != Cap)
                Application.targetFrameRate = Cap;
        }

        void OnDisable()
        {
            if (Application.targetFrameRate == Cap)
                Application.targetFrameRate = previousCap;
        }
    }
}

using System;
using NeoModLoader.api;
using UnityEngine;

namespace DivineDynasties.StartupConsole
{
    public sealed class Main : BasicMod<Main>
    {
        protected override void OnModLoad()
        {
            if (typeof(Actor).Module.ModuleVersionId != new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24"))
                throw new InvalidOperationException("Startup console candidate requires qualified build 719.");
            gameObject.AddComponent<StartupConsoleHider>();
        }
    }

    public sealed class StartupConsoleHider : MonoBehaviour
    {
        const float ReadinessDeadline = 300f;
        const float SearchWindow = 12f;
        const float Dwell = 1f;
        const float Interval = 0.5f;

        float started, next, readySince = -1f;
        int hideCalls;
        bool loggedFailure;

        public string StartupState { get; private set; } = "waiting";
        public int HideCalls => hideCalls;

        void Awake() { started = Time.realtimeSinceStartup; }

        void Finish(string state)
        {
            StartupState = state;
            enabled = false;
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now < next) return;
            next = now + Interval;
            bool ready = Config.game_loaded && !SmoothLoader.isLoading();
            if (!ready) readySince = -1f;

            // A temporary ready menu can immediately enter another loading phase.
            // Search time belongs to a continuous ready window, with a hard total cap.
            if (now - started > ReadinessDeadline + SearchWindow ||
                (!ready && now - started > ReadinessDeadline) ||
                (readySince >= 0f && now - readySince > SearchWindow))
            {
                bool failed = loggedFailure || hideCalls != 0;
                Finish(failed ? "failed" : "timeout");
                Debug.LogWarning("[StartupConsole] Startup visibility was not confirmed before the deadline.");
                return;
            }
            if (!ready) return;
            if (readySince < 0f) readySince = now;
            if (now - readySince < Dwell) return;

            bool found = false;
            bool hidden = true;
            foreach (var console in Resources.FindObjectsOfTypeAll<WorldBoxConsole.Console>())
            {
                if (console == null || !console.gameObject.scene.IsValid() || !console.gameObject.scene.isLoaded)
                    continue;
                found = true;
                if (!console.gameObject.activeSelf) continue;
                StartupState = "attempting";
                try
                {
                    hideCalls++;
                    console.Hide();
                }
                catch (Exception error)
                {
                    if (!loggedFailure)
                        Debug.LogWarning("[StartupConsole] Native Hide failed and will be retried: " + error.GetBaseException().Message);
                    loggedFailure = true;
                }
                if (console != null && console.gameObject.activeSelf)
                    hidden = false;
            }
            if (!found || !hidden) return;

            // The native Hide/Show methods set activeSelf. Confirm it before retiring
            // the startup hider so later manual reopening follows the normal game path.
            Finish(hideCalls == 0 ? "already-hidden" : "verified");
            if (hideCalls != 0)
                Debug.Log("[StartupConsole] Native console Hide invoked at startup, count=" + hideCalls);
            Debug.Log("[StartupConsole] Native visibility confirmed at startup, state=" + StartupState);
        }
    }
}

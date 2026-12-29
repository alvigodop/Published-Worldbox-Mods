using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NeoModLoader;
using NeoModLoader.api;

namespace WorldBoxFortificationInterop
{
    // Standalone loader pilot. Do not release until the native response, gate
    // lifecycle and publication tests admit the exact installed package.
    public sealed class FortificationAddon : BasicMod<FortificationAddon>
    {
        private const string FrontiersUid = "MIDNIGHT_FRONTIERS";
        private const string SiegeUid = "ROUGH_SHERIFF42_WALLS___SIEGES";
        private const string DiplomacyUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private static FortificationAddon active;
        private RuntimeWorldController controller;
        public static object QualificationReadback() => active==null ? null : new
        {
            ready=active.controller?.ActiveReady==true,
            telemetry=active.controller?.PilotReadback,
            held=active.held?.GetBaseException().Message
        };
        private RuntimeStartupWallFence startupFence;
        private MapStats pending;
        private Exception held;

        protected override void OnModLoad()
        {
            if(active!=null) throw new InvalidOperationException("Duplicate fortification addon.");
            active=this;
            if (typeof(Actor).Module.ModuleVersionId != new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24"))
                throw new InvalidOperationException("Fortification interoperability requires admitted WorldBox build 719.");
        }

        public override void PostInit()
        {
            base.PostInit();
            var front = Loaded(FrontiersUid, "Frontiers.Walls");
            var siege = Loaded(SiegeUid, "HelloWorld.WallBuilder");
            var government = Loaded(DiplomacyUid, "DiplomacyOverhaul.Policies");
            var frontPath = Path.Combine(front.mod.GetDeclaration().FolderPath, "Frontiers.dll");
            // Bind the pinned Frontiers DLL and all closed-shape readers before
            // enabling any per-world callback. The release stages original W&S.
            new NativeFrontiersRegistry(front.assembly, frontPath);
            bool Exact(Assembly a) => a == front.assembly || a == siege.assembly || a == government.assembly;
            bool Live(MapBox map, MapStats stats) => ReferenceEquals(map, World.world) &&
                ReferenceEquals(stats, map.map_stats) && Config.game_loaded && !SmoothLoader.isLoading();
            bool Ready(MapStats stats) => stats != null && ReferenceEquals(stats, pending);
            // Bind the wall schedulers before creating the map watcher. If later
            // attachment faults, they remain held instead of racing unguarded.
            startupFence = new RuntimeStartupWallFence(front.assembly,siege.assembly,
                () => held==null && controller?.ActiveReady==true);
            try { controller = new RuntimeWorldController(Live, Ready,
                boundary => new RuntimeFortificationSession(front.assembly, siege.assembly, government.assembly,
                    frontPath, Exact, boundary.CurrentMap, Ready, observedPilotMaintenance:true, gatePilot:true),
                problem => { held = problem; LogInfo("Fortification addon is held: " + problem.GetBaseException().Message); }); }
            catch(Exception problem) { held=problem; LogInfo("Fortification startup held: "+problem.GetBaseException().Message); }
        }

        private static (IMod mod, Assembly assembly) Loaded(string uid, string contract)
        {
            var matches = WorldBoxMod.LoadedMods.Where(m => m?.GetDeclaration()?.UID==uid).ToArray();
            if(matches.Length!=1) throw new InvalidOperationException("Expected one admitted loaded mod: " + uid);
            var asm = matches[0].GetType().Assembly;
            if(asm.IsDynamic || asm.GetType(contract,false)==null)
                throw new InvalidOperationException("Loaded mod does not identify its reviewed contract: " + uid);
            return (matches[0],asm);
        }

        private void Update()
        {
            if(controller==null || held!=null) return;
            var map=World.world;
            // Only feed the post-load candidate; RuntimeWorldBoundary must
            // independently observe native clear and post-ready callbacks.
            pending=map!=null && Config.game_loaded && !SmoothLoader.isLoading() &&
                !map.isGameplayControlsLocked() ? map.map_stats : null;
            controller.Tick();
        }

        private void OnDestroy()
        {
            controller?.Dispose();
            controller=null;
            startupFence?.Dispose();
            startupFence=null;
            pending=null;
            if(ReferenceEquals(active,this)) active=null;
        }
    }
}

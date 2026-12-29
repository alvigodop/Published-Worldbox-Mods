using System;
using System.IO;
using System.Linq;
using HarmonyLib;

namespace DivineDynasties.WorldCheckpoints
{
    internal static class SaveCompatibility
    {
        internal const string HarmonyId = "driftai.worldbox.world-checkpoints.save";
        const string GameAssembly = "51D275F0168BE2F6CA26341AB292406714E694E0270EAFCB25B999D5DF6DD69F";
        const string HistoryFile = "economics-history.txt";
        const string EventsFile = "economics-events.txt";
        static Type historyService;
        static Type eventService;

        internal static Harmony Install()
        {
            if (SnapshotStore.Digest(typeof(SaveManager).Assembly.Location) != GameAssembly)
                throw new InvalidOperationException("WorldCheckpoints requires WorldBox build 719.");

            var harmony = new Harmony(HarmonyId);
            try
            {
                Patch(harmony, typeof(AutoSaveManager), "autoSave", new[] { typeof(bool), typeof(bool) }, nameof(AllowSave));
                Patch(harmony, typeof(SaveManager), "saveToCurrentPath", Type.EmptyTypes, nameof(AllowSave));
                Patch(harmony, typeof(WorkshopMapData), "currentMapToWorkshop", Type.EmptyTypes, nameof(AllowSave));
                Patch(harmony, typeof(SaveManager), "saveWorldToDirectory",
                    new[] { typeof(string), typeof(bool), typeof(bool) }, nameof(FilterDirectorySave));
                Patch(harmony, typeof(SaveManager), "saveMapData",
                    new[] { typeof(string), typeof(bool) }, nameof(FilterDirectorySave));
                return harmony;
            }
            catch
            {
                harmony.UnpatchSelf();
                throw;
            }
        }

        static void Patch(Harmony harmony, Type type, string name, Type[] arguments, string prefix)
        {
            var target = type == null ? null : AccessTools.DeclaredMethod(type, name, arguments);
            if (target == null) throw new MissingMethodException(type?.FullName, name);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(SaveCompatibility), prefix)
            {
                priority = Priority.First,
            });
        }

        internal static void BindEconomics()
        {
            historyService = AccessTools.TypeByName("EconomyMod.Services.HistoryService");
            eventService = AccessTools.TypeByName("EconomyMod.Services.EventStreamService");
            var nativeSave = AccessTools.DeclaredMethod(typeof(SaveManager), "saveWorldToDirectory",
                new[] { typeof(string), typeof(bool), typeof(bool) });
            var patches = Harmony.GetPatchInfo(nativeSave);
            if (patches != null && patches.Owners.Contains("com.classicaleconomics.nationsave"))
                throw new InvalidOperationException("WorldCheckpoints cannot safely rewind alongside active Classical Economics nation-save hooks.");
            if ((historyService == null) != (eventService == null))
                throw new InvalidOperationException("WorldCheckpoints could not resolve both optional economics history services.");
        }

        static void SaveObservation(Type service, string folder, string file)
        {
            string data = (string)AccessTools.Method(service, "Serialize", Type.EmptyTypes).Invoke(null, null);
            File.WriteAllText(Path.Combine(folder, file), data ?? "");
        }

        internal static void RestoreEconomics(string folder)
        {
            if (historyService == null) return;
            string history = File.ReadAllText(Path.Combine(folder, HistoryFile));
            string events = File.ReadAllText(Path.Combine(folder, EventsFile));
            AccessTools.Method(historyService, "Restore", new[] { typeof(string) }).Invoke(null, new object[] { history });
            AccessTools.Method(eventService, "Restore", new[] { typeof(string) }).Invoke(null, new object[] { events });
        }

        static bool AllowSave() => Main.Instance == null || !Main.Instance.Preview;

        static bool FilterDirectorySave(ref string pFolder)
        {
            if (AllowSave()) return true;
            // Scope any third-party save postfix triggered while previewing to a disposable folder.
            pFolder = Main.Instance.BlockedSaveFolder();
            return false;
        }

        internal static void Capture(string folder)
        {
            var chronicle = AccessTools.TypeByName("Chronicle.ChronicleRecorder");
            var recorder = chronicle == null ? null : AccessTools.Field(chronicle, "instance")?.GetValue(null);
            var history = recorder == null ? null : AccessTools.Field(chronicle, "history")?.GetValue(recorder);
            bool expectChronicle = history != null &&
                (int)AccessTools.Property(history.GetType(), "Count").GetValue(history) > 0;
            var forge = AccessTools.TypeByName("WorldForge.History.WorldHistoryRuntime");
            bool expectForge = forge != null && AccessTools.Property(forge, "CurrentTimeline").GetValue(null) != null;

            if (SaveManager.saveWorldToDirectory(folder, true, true) == null)
                throw new IOException("Native save did not return a completed map.");
            if (historyService != null)
            {
                SaveObservation(historyService, folder, HistoryFile);
                SaveObservation(eventService, folder, EventsFile);
            }

            if (expectChronicle) RequireAnyFile(folder, "chronicle-719.dat", "chronicle.dat");
            if (expectForge) RequireFile(folder, "worldforge.history.json.gz");
            if (AccessTools.TypeByName("OceanBox.Core.OceanManager") != null)
                RequireFile(folder, "oceanbox.state.json.gz");
            if (AccessTools.TypeByName("LivingWorld.Simulation.Planet") != null)
                RequireFile(folder, "living_world.dat");
        }

        static void RequireFile(string folder, string name)
        {
            var file = new FileInfo(Path.Combine(folder, name));
            if (!file.Exists || file.Length == 0)
                throw new IOException("Checkpoint is missing " + name + ".");
        }

        static void RequireAnyFile(string folder, params string[] names)
        {
            foreach (var name in names)
            {
                var file = new FileInfo(Path.Combine(folder, name));
                if (file.Exists && file.Length > 0) return;
            }
            throw new IOException("Checkpoint is missing " + string.Join(" or ", names) + ".");
        }
    }
}

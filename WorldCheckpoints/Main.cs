using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DivineDynasties.WorldCheckpoints
{
    public sealed class Main : BasicMod<Main>
    {
        const string TrackKey = "dd_checkpoints_719_track";

        Harmony harmony;
        SnapshotStore store;
        MapStats observed;
        MapStats beforeLoad;
        CheckpointRecord requested;
        CheckpointRecord viewed;
        CheckpointRecord live;
        string choiceBefore;
        WorkshopMapData workshopBefore;
        int slotBefore;
        bool pausedBefore;
        bool returning;
        bool loadFailed;
        bool recording;
        float due;
        float loadDeadline;
        int interval = 60;
        int limit = 8;

        internal bool Active => harmony != null;
        internal bool Preview => requested != null || viewed != null || loadFailed;
        static bool Ready => Config.game_loaded && World.world?.map_stats != null && !SmoothLoader.isLoading();

        protected override void OnModLoad()
        {
            try
            {
                harmony = SaveCompatibility.Install();
                var cfg = GetConfig();
                if (cfg != null && cfg["Default"] != null)
                {
                    var settings = cfg["Default"];
                    if (settings["saveInterval"] != null)
                        OnSaveIntervalChanged(settings["saveInterval"].IntVal);
                    if (settings["maxSaves"] != null)
                        OnMaxSavesChanged(settings["maxSaves"].IntVal);
                }
                Debug.Log("[WorldCheckpoints] Build 719 ready. Recording is off.");
            }
            catch (Exception error)
            {
                harmony?.UnpatchSelf();
                harmony = null;
                Debug.LogWarning("[WorldCheckpoints] Disabled: " + error.Message);
            }
        }

        void Update()
        {
            if (harmony == null) return;
            try
            {
                if (requested != null)
                {
                    CompleteLoad();
                    return;
                }
                if (!Ready) return;
                RefreshWorld();
                if (Preview) Config.paused = true;
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    if (Input.GetKeyDown(KeyCode.R)) ToggleRecording();
                    else if (Input.GetKeyDown(KeyCode.S)) CaptureManual();
                    else if (Input.GetKeyDown(KeyCode.LeftArrow)) Seek(-1);
                    else if (Input.GetKeyDown(KeyCode.RightArrow)) Seek(1);
                    else if (Input.GetKeyDown(KeyCode.End)) ReturnLive();
                    else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Branch();
                }
                if (recording && !Preview && !Config.paused && Time.realtimeSinceStartup >= due)
                    CaptureManual();
            }
            catch (Exception error)
            {
                recording = false;
                Debug.LogWarning("[WorldCheckpoints] " + error.GetBaseException().Message);
                Tip(error.GetBaseException().Message);
            }
        }

        void RefreshWorld()
        {
            var stats = World.world.map_stats;
            if (ReferenceEquals(observed, stats)) return;
            observed = stats;
            recording = false;
            viewed = live = null;
            loadFailed = false;
        }

        void UseStore()
        {
            if (store != null) return;
            SaveCompatibility.BindEconomics();
            string profile = SaveManager.persistentDataPath;
            if (string.IsNullOrWhiteSpace(profile))
                throw new InvalidOperationException("Checkpoint storage requires the native save root.");
            store = new SnapshotStore(Path.Combine(profile, "DivineDynastiesCheckpoints719"));
        }

        static string ReadTrack(MapStats stats)
        {
            string id = null;
            stats.custom_data?.get(TrackKey, out id);
            return Guid.TryParseExact(id, "N", out _) ? id : null;
        }

        static void WriteTrack(MapStats stats, string id)
        {
            if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
            stats.custom_data.set(TrackKey, id);
        }

        static string BaseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "World";
            return name.Length <= 100 ? name : name.Substring(0, 100);
        }

        void RequireReady()
        {
            if (harmony == null || !Ready || requested != null)
                throw new InvalidOperationException("WorldCheckpoints requires a fully loaded world.");
            RefreshWorld();
        }

        internal bool ToggleRecording()
        {
            RequireReady();
            if (Preview) throw new InvalidOperationException("Exit checkpoint preview before recording.");
            if (!recording)
            {
                CaptureCheckpoint(false);
                recording = true;
            }
            else recording = false;
            Tip(recording ? "World Checkpoints recording on" : "World Checkpoints recording off");
            return recording;
        }

        internal CheckpointRecord CaptureManual()
        {
            RequireReady();
            if (Preview) throw new InvalidOperationException("Exit checkpoint preview before capturing.");
            var snapshot = CaptureCheckpoint(false);
            Tip("World checkpoint saved");
            return snapshot;
        }

        CheckpointRecord CaptureCheckpoint(bool returnPoint, string protectedCheckpoint = null)
        {
            UseStore();
            var stats = World.world.map_stats;
            string track = ReadTrack(stats);
            if (track == null)
            {
                track = Guid.NewGuid().ToString("N");
                WriteTrack(stats, track);
            }
            var watch = Stopwatch.StartNew();
            var snapshot = store.Publish(new CheckpointRecord
            {
                Track = track,
                Name = stats.name ?? "",
                WorldTime = stats.world_time,
                ReturnPoint = returnPoint,
            }, SaveCompatibility.Capture, limit, live?.Id ?? protectedCheckpoint);
            due = Time.realtimeSinceStartup + interval;
            Debug.Log("[WorldCheckpoints] Captured checkpoint in " + watch.ElapsedMilliseconds + " ms.");
            return snapshot;
        }

        internal void Seek(int direction)
        {
            RequireReady();
            if (loadFailed) throw new InvalidOperationException("Return to the live checkpoint first.");
            string track = ReadTrack(observed);
            if (track == null) throw new InvalidOperationException("Capture a checkpoint first.");
            UseStore();
            double time = viewed?.WorldTime ?? observed.world_time;
            var choices = store.ReadPublished().Where(s => s.Track == track && !s.ReturnPoint);
            var target = direction < 0
                ? choices.Where(s => s.WorldTime < time && s.Id != viewed?.Id).OrderByDescending(s => s.WorldTime).FirstOrDefault()
                : choices.Where(s => s.WorldTime > time && s.Id != viewed?.Id && (live == null || s.WorldTime < live.WorldTime))
                    .OrderBy(s => s.WorldTime).FirstOrDefault();
            if (target == null)
            {
                if (direction > 0 && viewed != null) ReturnLive();
                else Tip("No earlier checkpoint");
                return;
            }

            store.Verify(target);
            if (viewed == null)
            {
                choiceBefore = SaveManager.currentSavePath;
                workshopBefore = SaveManager.currentWorkshopMapData;
                slotBefore = SaveManager.currentSlot;
                pausedBefore = Config.paused;
                live = CaptureCheckpoint(true, target.Id);
                store.Verify(target);
            }
            BeginLoad(target, false);
        }

        internal void ReturnLive()
        {
            RequireReady();
            if (live == null) return;
            BeginLoad(live, true);
        }

        void BeginLoad(CheckpointRecord snapshot, bool returnToLive)
        {
            store.Verify(snapshot);
            requested = snapshot;
            beforeLoad = observed;
            returning = returnToLive;
            loadDeadline = Time.realtimeSinceStartup + 180f;
            Config.paused = true;
            SaveManager.clearCurrentSelectedWorld();
            try
            {
                World.world.save_manager.loadWorld(snapshot.Folder, false);
            }
            catch
            {
                requested = null;
                loadFailed = true;
                throw;
            }
        }

        void CompleteLoad()
        {
            if (Ready && !ReferenceEquals(beforeLoad, World.world.map_stats))
            {
                var stats = World.world.map_stats;
                if (ReadTrack(stats) != requested.Track || stats.name != requested.Name ||
                    Math.Abs(stats.world_time - requested.WorldTime) > 0.0001)
                {
                    FailLoad();
                    return;
                }
                try
                {
                    SaveCompatibility.RestoreEconomics(requested.Folder);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("[WorldCheckpoints] Snapshot observation restore failed: " + error.GetBaseException().Message);
                    FailLoad();
                    return;
                }
                observed = stats;
                CheckpointRecord loaded = requested;
                requested = null;
                beforeLoad = null;
                loadFailed = false;
                if (returning)
                {
                    SaveManager.currentSavePath = choiceBefore;
                    SaveManager.currentWorkshopMapData = workshopBefore;
                    SaveManager.currentSlot = slotBefore;
                    live = viewed = null;
                    Config.paused = pausedBefore;
                    due = Time.realtimeSinceStartup + interval;
                    Tip("Returned to the live checkpoint");
                }
                else
                {
                    viewed = loaded;
                    stats.name = BaseName(loaded.Name) + " [Checkpoint " + loaded.Id.Substring(0, 8) + "]";
                    Config.paused = true;
                    Tip("Checkpoint view. Shift + End returns to live. Shift + Enter starts a branch.");
                }
                return;
            }
            if (Time.realtimeSinceStartup >= loadDeadline) FailLoad();
        }

        void FailLoad()
        {
            requested = null;
            observed = World.world?.map_stats;
            loadFailed = true;
            recording = false;
            Debug.LogWarning("[WorldCheckpoints] Native load did not match the selected checkpoint.");
            Tip("Checkpoint load stopped. Shift + End restores your live checkpoint.");
        }

        internal void Branch()
        {
            RequireReady();
            if (viewed == null || loadFailed) return;
            string id = Guid.NewGuid().ToString("N");
            WriteTrack(observed, id);
            observed.name = BaseName(viewed.Name) + " [Branch " + id.Substring(0, 8) + "]";
            SaveManager.clearCurrentSelectedWorld();
            requested = viewed = live = null;
            recording = false;
            Config.paused = true;
            Tip("Timeline branch created. Save it in a new slot.");
        }

        internal string BlockedSaveFolder() => store.BlockedSaveFolder();

        static void Tip(string message)
        {
            WorldTip.instance?.show(message, false, "top", 4f);
        }

        public static void OnSaveIntervalChanged(int value)
        {
            if (Instance != null) Instance.interval = Math.Max(30, Math.Min(300, value));
        }

        public static void OnMaxSavesChanged(int value)
        {
            if (Instance != null) Instance.limit = Math.Max(3, Math.Min(20, value));
        }

        void OnApplicationQuit()
        {
            store?.Dispose();
        }
    }
}

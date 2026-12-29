using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
#if !THIRD_PARTY_COMPAT_TESTS
using HarmonyLib;
using UnityEngine;
#endif

namespace DivineDynasties.ThirdPartyCompat
{
    /// <summary>
    /// Pure sidecar digest binding helper for stock Chronicle 1.3.0 saves.
    /// Stores the SHA-256 of map.wbox in chronicle.dat.map-sha256 so an unrelated world
    /// with the same map dimensions can never load another world's Chronicle sidecar.
    /// </summary>
    internal static class ChronicleSidecarDigest
    {
        internal const string DataFile = "chronicle.dat";
        internal const string DigestFile = "chronicle.dat.map-sha256";

        internal static string ComputeMapSha256(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            string mapPath = Path.Combine(folder, "map.wbox");
            if (!File.Exists(mapPath)) return null;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(mapPath))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal static bool WriteBinding(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            string dataPath = Path.Combine(folder, DataFile);
            if (!File.Exists(dataPath)) return false;
            string digest = ComputeMapSha256(folder);
            if (string.IsNullOrEmpty(digest)) return false;
            string digestPath = Path.Combine(folder, DigestFile);
            string tmpPath = digestPath + ".tmp";
            File.WriteAllText(tmpPath, digest);
            if (File.Exists(digestPath)) File.Delete(digestPath);
            File.Move(tmpPath, digestPath);
            return true;
        }

        internal static bool ValidateBinding(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return true;
            string digestPath = Path.Combine(folder, DigestFile);
            if (!File.Exists(digestPath)) return true; // Legacy unbound save: allow normal upstream behavior.
            string expected = File.ReadAllText(digestPath).Trim().ToLowerInvariant();
            string actual = ComputeMapSha256(folder);
            return !string.IsNullOrEmpty(actual) && string.Equals(expected, actual, StringComparison.Ordinal);
        }
    }

#if !THIRD_PARTY_COMPAT_TESTS
    /// <summary>
    /// Independently written MIT runtime guard for separately installed Chronicle 1.3.0.
    /// Enforces per-world MapStats epoch isolation, guards saveTo against failed native saves,
    /// and binds chronicle.dat sidecars to map.wbox SHA-256 digests without redistributing
    /// any Chronicle code.
    /// </summary>
    internal static class ChronicleGuard
    {
        internal static int ActivePatchCount { get; private set; }

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static FieldInfo _historyField;
        private static FieldInfo _lastMonthField;
        private static FieldInfo _waitingField;
        private static object _boundStats;
        private static bool _lastSaveSucceeded = true;

        internal static void TryBind(Harmony harmony)
        {
            ActivePatchCount = 0;
            try
            {
                var recorderType = AccessTools.TypeByName("Chronicle.ChronicleRecorder");
                var historyType = AccessTools.TypeByName("Chronicle.ChronicleHistory");
                if (recorderType == null || historyType == null) return;

                _historyField = AccessTools.Field(recorderType, "history");
                _lastMonthField = AccessTools.Field(recorderType, "_last_month");
                _waitingField = AccessTools.Field(recorderType, "_waiting_for_world");

                var updateMethod = AccessTools.DeclaredMethod(recorderType, "Update", Type.EmptyTypes);
                if (updateMethod != null)
                {
                    harmony.Patch(updateMethod, prefix: new HarmonyMethod(typeof(ChronicleGuard), nameof(RecorderUpdatePrefix)));
                    ActivePatchCount++;
                }

                var readyMethod = AccessTools.DeclaredMethod(recorderType, "onWorldReady", Type.EmptyTypes);
                if (readyMethod != null)
                {
                    harmony.Patch(readyMethod, prefix: new HarmonyMethod(typeof(ChronicleGuard), nameof(RecorderWorldReadyPrefix)));
                    ActivePatchCount++;
                }

                var nativeSave = AccessTools.DeclaredMethod(typeof(SaveManager), nameof(SaveManager.saveWorldToDirectory),
                    new[] { typeof(string), typeof(bool), typeof(bool) });
                if (nativeSave != null)
                {
                    harmony.Patch(nativeSave, postfix: new HarmonyMethod(typeof(ChronicleGuard), nameof(NativeSavePostfix))
                    {
                        priority = Priority.First,
                    });
                    ActivePatchCount++;
                }

                var saveToMethod = AccessTools.DeclaredMethod(recorderType, "saveTo", new[] { typeof(string) });
                if (saveToMethod != null)
                {
                    harmony.Patch(saveToMethod, prefix: new HarmonyMethod(typeof(ChronicleGuard), nameof(RecorderSaveToPrefix)));
                    ActivePatchCount++;
                }

                var historySave = AccessTools.DeclaredMethod(historyType, "save", new[] { typeof(string) });
                if (historySave != null)
                {
                    harmony.Patch(historySave, postfix: new HarmonyMethod(typeof(ChronicleGuard), nameof(HistorySavePostfix)));
                    ActivePatchCount++;
                }

                var historyLoad = AccessTools.DeclaredMethod(historyType, "load", new[] { typeof(string) });
                if (historyLoad != null)
                {
                    harmony.Patch(historyLoad, prefix: new HarmonyMethod(typeof(ChronicleGuard), nameof(HistoryLoadPrefix)));
                    ActivePatchCount++;
                }

                if (ActivePatchCount > 0)
                    Debug.Log("[ThirdPartyCompat] Chronicle world-epoch & save-digest guard bound (" + ActivePatchCount + " hooks).");
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] Chronicle guard skipped: " + error.Message);
            }
        }

        private static object CurrentMapStats()
        {
            return World.world == null || MapStatsField == null ? null : MapStatsField.GetValue(World.world);
        }

        private static void RecorderUpdatePrefix(object __instance)
        {
            if (__instance == null) return;
            var stats = CurrentMapStats();
            if (stats == null) return;
            if (!ReferenceEquals(stats, _boundStats))
            {
                _boundStats = stats;
                if (_historyField != null) _historyField.SetValue(__instance, null);
                if (_lastMonthField != null) _lastMonthField.SetValue(__instance, -1);
            }
        }

        private static void RecorderWorldReadyPrefix()
        {
            _boundStats = CurrentMapStats();
        }

        private static void NativeSavePostfix(object __result)
        {
            _lastSaveSucceeded = __result != null;
        }

        private static bool RecorderSaveToPrefix(object __instance)
        {
            if (__instance == null || !_lastSaveSucceeded) return false;
            if (_waitingField != null && Equals(_waitingField.GetValue(__instance), true)) return false;
            var stats = CurrentMapStats();
            if (stats == null || !ReferenceEquals(stats, _boundStats)) return false;
            return true;
        }

        private static void HistorySavePostfix(string __0)
        {
            try { ChronicleSidecarDigest.WriteBinding(__0); }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] Chronicle sidecar digest write skipped: " + error.Message);
            }
        }

        private static bool HistoryLoadPrefix(string __0, ref object __result)
        {
            try
            {
                if (!ChronicleSidecarDigest.ValidateBinding(__0))
                {
                    Debug.LogWarning("[ThirdPartyCompat] Rejected Chronicle sidecar with mismatched map.wbox SHA-256.");
                    __result = null;
                    return false;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[ThirdPartyCompat] Chronicle sidecar digest check error: " + error.Message);
            }
            return true;
        }
    }
#endif
}

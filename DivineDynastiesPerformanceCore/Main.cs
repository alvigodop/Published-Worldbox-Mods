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

        protected override void OnModLoad()
        {
            try { AutosaveMetadata.Bind(); }
            catch (Exception error) { Debug.LogWarning("[Performance Core] Autosave metadata cache unavailable: " + error.Message); }
        }
    }

    // The build-719 autosave catalogue needs only the validated map name and
    // timestamp. Native autosave reads the same full metadata repeatedly for
    // listing and retention. Cache only those two values, bound to exact bytes.
    internal static class AutosaveMetadata
    {
        sealed class Entry
        {
            internal string Signature, Name;
            internal double Timestamp;
        }
        const int MaximumEntries = 64;
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        static readonly object sync = new object();
        internal static long Hits { get; private set; }
        internal static long NativeReads { get; private set; }

        internal static void Bind()
        {
            if (typeof(SaveManager).Module.ModuleVersionId != new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24")) return;
            var target = AccessTools.DeclaredMethod(typeof(AutoSaveManager), "getAutoSaves", Type.EmptyTypes);
            if (target == null) return;
            new Harmony("driftai.worldbox.performance-core.autosave")
                .Patch(target, transpiler: new HarmonyMethod(typeof(AutosaveMetadata), nameof(ReuseValidatedMetadata)));
        }
        internal static IEnumerable<CodeInstruction> ReuseValidatedMetadata(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var read = AccessTools.DeclaredMethod(typeof(SaveManager), "getMetaFor", new[] { typeof(string) });
            var matches = code.Where(c => c.Calls(read)).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("Native autosave metadata reader changed.");
            matches[0].operand = AccessTools.DeclaredMethod(typeof(AutosaveMetadata), nameof(ReadValidated));
            return code;
        }
        static string Signature(string metadata)
        {
            try
            {
                using (var stream = new System.IO.FileStream(metadata, System.IO.FileMode.Open,
                    System.IO.FileAccess.Read, System.IO.FileShare.Read, 65536, System.IO.FileOptions.SequentialScan))
                {
                    if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    {
                        try { return Convert.ToBase64String(NativeSha256(stream)); }
                        catch (Exception error) when (error is DllNotFoundException || error is EntryPointNotFoundException ||
                            error is BadImageFormatException || error is System.Security.Cryptography.CryptographicException)
                        { stream.Position = 0; }
                    }
                    using (var digest = System.Security.Cryptography.SHA256.Create())
                        return Convert.ToBase64String(digest.ComputeHash(stream));
                }
            }
            catch (System.IO.IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
        // Mono's SHA256Cng and SHA256CryptoServiceProvider both wrap the managed
        // implementation. Use Windows CNG's streaming SHA-256 for large metadata;
        // fallback is the exact same SHA-256, not a weaker identity heuristic.
        [System.Runtime.InteropServices.DllImport("bcrypt.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string implementation, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        static extern int BCryptCreateHash(IntPtr algorithm, out IntPtr hash, IntPtr hashObject, int objectLength, IntPtr secret, int secretLength, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        static extern int BCryptHashData(IntPtr hash, byte[] input, int length, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        static extern int BCryptFinishHash(IntPtr hash, byte[] output, int length, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        static extern int BCryptDestroyHash(IntPtr hash);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm, int flags);
        static void CheckStatus(int status)
        {
            if (status != 0) throw new System.Security.Cryptography.CryptographicException(status);
        }
        static byte[] NativeSha256(System.IO.Stream stream)
        {
            IntPtr algorithm = IntPtr.Zero, hash = IntPtr.Zero;
            try
            {
                CheckStatus(BCryptOpenAlgorithmProvider(out algorithm, "SHA256", null, 0));
                CheckStatus(BCryptCreateHash(algorithm, out hash, IntPtr.Zero, 0, IntPtr.Zero, 0, 0));
                var buffer = new byte[256 * 1024]; int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
                    CheckStatus(BCryptHashData(hash, buffer, count, 0));
                var result = new byte[32];
                CheckStatus(BCryptFinishHash(hash, result, result.Length, 0));
                return result;
            }
            finally
            {
                if (hash != IntPtr.Zero) BCryptDestroyHash(hash);
                if (algorithm != IntPtr.Zero) BCryptCloseAlgorithmProvider(algorithm, 0);
            }
        }
        static MapMetaData ReadValidated(string path)
        {
            // Do not intercept the normal save browser/loader or change native
            // missing/corrupt handling. Only this one catalogue call is replaced.
            path = SaveManager.folderPath(path);
            string metadata = System.IO.Path.GetFullPath(SaveManager.generateMetaPath(path));
            var signature = SaveManager.doesSaveExist(path) ? Signature(metadata) : null;
            if (signature != null)
            {
                lock (sync)
                {
                    if (cache.TryGetValue(metadata, out var entry) && entry.Signature == signature)
                    {
                        Hits++;
                        return new MapMetaData { mapStats = new MapStats { name = entry.Name }, timestamp = entry.Timestamp };
                    }
                    cache.Remove(metadata);
                }
            }
            NativeReads++;
            var result = SaveManager.getMetaFor(path);
            // A changed/missing file or failed native read is never carried.
            if (signature != null && result?.mapStats != null && SaveManager.doesSaveExist(path) && Signature(metadata) == signature)
            {
                lock (sync)
                {
                    if (cache.Count >= MaximumEntries) cache.Clear();
                    cache[metadata] = new Entry { Signature = signature, Name = result.mapStats.name, Timestamp = result.timestamp };
                }
            }
            return result;
        }
    }
}

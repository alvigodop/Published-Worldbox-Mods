using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GeneticsPlus.Data
{
    public static class PresetStore
    {
        public const string USER_DIR = "presets";
        public const string BUILTIN_DIR = "presets/_builtin";

        private static List<Preset> _cache;

        public static IReadOnlyList<Preset> All
        {
            get
            {
                if (_cache == null) Reload();
                return _cache;
            }
        }

        public static void Reload()
        {
            _cache = new List<Preset>();
            try
            {
                string modPath = GetModFolderPath();
                if (modPath == null) return;

                LoadFromDir(Path.Combine(modPath, BUILTIN_DIR), builtin: true);
                LoadFromDir(Path.Combine(modPath, USER_DIR), builtin: false);

                Debug.Log($"{GeneticsPlusMain.LOG_TAG} PresetStore: loaded {_cache.Count} preset(s).");
            }
            catch (Exception ex)
            {
                Debug.LogError($"{GeneticsPlusMain.LOG_TAG} PresetStore.Reload failed: {ex.Message}");
            }
        }

        private static void LoadFromDir(string dir, bool builtin)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    string json = File.ReadAllText(file);
                    var data = JsonUtility.FromJson<PresetData>(json);
                    if (data == null) continue;
                    if (string.IsNullOrEmpty(data.name)) data.name = Path.GetFileNameWithoutExtension(file);
                    _cache.Add(Preset.FromData(data, builtin, file));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"{GeneticsPlusMain.LOG_TAG} PresetStore: failed to load {file}: {ex.Message}");
                }
            }
        }

        public static Preset CaptureFromActor(Actor actor, string name)
        {
            var p = new Preset
            {
                Name = name,
                Kind = PresetKind.Literal,
                Propagate = GeneticsStore.GetPropagate(actor),
            };
            foreach (var kv in GeneticsStore.Enumerate(actor))
            {
                p.Chances[kv.Key] = kv.Value;
            }
            return p;
        }

        public static bool Save(Preset preset)
        {
            try
            {
                string modPath = GetModFolderPath();
                if (modPath == null) return false;

                string dir = Path.Combine(modPath, USER_DIR);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string safeName = Sanitize(preset.Name);
                if (string.IsNullOrEmpty(safeName)) safeName = "preset";
                string filePath = Path.Combine(dir, safeName + ".json");

                int i = 1;
                while (File.Exists(filePath) && (preset.FilePath == null || !PathEquals(preset.FilePath, filePath)))
                {
                    filePath = Path.Combine(dir, $"{safeName}_{i}.json");
                    i++;
                }

                File.WriteAllText(filePath, JsonUtility.ToJson(preset.ToData(), prettyPrint: true));
                preset.FilePath = filePath;
                preset.IsBuiltin = false;

                Reload();
                Debug.Log($"{GeneticsPlusMain.LOG_TAG} Preset saved: {filePath}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{GeneticsPlusMain.LOG_TAG} PresetStore.Save failed: {ex.Message}");
                return false;
            }
        }

        public static bool Delete(Preset preset)
        {
            if (preset == null || preset.IsBuiltin || string.IsNullOrEmpty(preset.FilePath)) return false;
            try
            {
                if (File.Exists(preset.FilePath)) File.Delete(preset.FilePath);
                Reload();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{GeneticsPlusMain.LOG_TAG} PresetStore.Delete failed: {ex.Message}");
                return false;
            }
        }

        public static int Apply(Preset preset, Actor actor)
        {
            if (preset == null || actor == null) return 0;
            int touched = 0;

            switch (preset.Kind)
            {
                case PresetKind.AllOff:
                    GeneticsStore.ClearAll(actor);
                    GeneticsStore.SetPropagate(actor, preset.Propagate);
                    return -1;

                case PresetKind.AllMax:
                {
                    var traits = actor.getTraits();
                    if (traits != null)
                    {
                        foreach (var t in traits)
                        {
                            if (t == null) continue;
                            GeneticsStore.SetChance(actor, t.id, preset.Chance);
                            touched++;
                        }
                    }
                    GeneticsStore.SetPropagate(actor, preset.Propagate);
                    return touched;
                }

                case PresetKind.Literal:
                default:
                {
                    foreach (var kv in preset.Chances)
                    {
                        GeneticsStore.SetChance(actor, kv.Key, kv.Value);
                        touched++;
                    }
                    GeneticsStore.SetPropagate(actor, preset.Propagate);
                    return touched;
                }
            }
        }

        private static string GetModFolderPath()
        {
            var instance = GeneticsPlusMain.Instance;
            if (instance == null) return null;
            var decl = instance.GetDeclaration();
            return decl?.FolderPath;
        }

        private static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "preset";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
            }
            return new string(chars).Trim();
        }

        private static bool PathEquals(string a, string b)
        {
            try { return Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
}

using System;
using System.Collections.Generic;

namespace GeneticsPlus.Data
{
    public enum PresetKind
    {
        Literal,
        AllMax,
        AllOff,
    }

    [Serializable]
    public class TraitChanceEntry
    {
        public string id;
        public float chance;
    }

    [Serializable]
    public class PresetData
    {
        public string name = "";
        public string type = "literal";
        public bool propagate = false;
        public float chance = 1.0f;
        public TraitChanceEntry[] chances;
    }

    public class Preset
    {
        public string Name;
        public PresetKind Kind;
        public bool Propagate;
        public float Chance;
        public Dictionary<string, float> Chances = new Dictionary<string, float>();

        public bool IsBuiltin;
        public string FilePath;

        public static Preset FromData(PresetData d, bool builtin, string path)
        {
            var p = new Preset
            {
                Name = d.name ?? "(unnamed)",
                Kind = ParseKind(d.type),
                Propagate = d.propagate,
                Chance = d.chance,
                IsBuiltin = builtin,
                FilePath = path,
            };
            if (d.chances != null)
            {
                foreach (var e in d.chances)
                {
                    if (e == null || string.IsNullOrEmpty(e.id)) continue;
                    p.Chances[e.id] = e.chance;
                }
            }
            return p;
        }

        public PresetData ToData()
        {
            var entries = new List<TraitChanceEntry>(Chances.Count);
            foreach (var kv in Chances)
            {
                entries.Add(new TraitChanceEntry { id = kv.Key, chance = kv.Value });
            }
            return new PresetData
            {
                name = Name,
                type = KindToString(Kind),
                propagate = Propagate,
                chance = Chance,
                chances = entries.ToArray(),
            };
        }

        private static PresetKind ParseKind(string s)
        {
            if (string.IsNullOrEmpty(s)) return PresetKind.Literal;
            switch (s.Trim().ToLowerInvariant())
            {
                case "all_max": return PresetKind.AllMax;
                case "all_off": return PresetKind.AllOff;
                default: return PresetKind.Literal;
            }
        }

        private static string KindToString(PresetKind k)
        {
            switch (k)
            {
                case PresetKind.AllMax: return "all_max";
                case PresetKind.AllOff: return "all_off";
                default: return "literal";
            }
        }
    }
}

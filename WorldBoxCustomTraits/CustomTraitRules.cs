using System;
using System.Collections.Generic;

namespace DivineDynasties.CustomTraits
{
    public sealed class CustomTraitSpec
    {
        public string Id = "";
        public bool Enabled = true;
        public string Name = "";
        public string Description = "";
        public string GroupId = "special";
        public string IconFromTrait = "ambitious";
        public double BirthChance;
        public double InheritChance;
        public List<string> Opposites = new List<string>();
        public Dictionary<string, float> Stats = new Dictionary<string, float>(StringComparer.Ordinal);
    }

    // Pure deterministic validation and probability rules for user-authored traits.
    public static class CustomTraitRules
    {
        public const int MaxCustomTraits = 64;
        public const float MaxAbsStatValue = 500f;

        private static readonly HashSet<string> ValidGroups = new HashSet<string>(StringComparer.Ordinal)
        {
            "body", "mind", "spirit", "acquired", "special", "misc", "fun"
        };

        private static readonly HashSet<string> AllowedStats = new HashSet<string>(StringComparer.Ordinal)
        {
            "health", "damage", "armor", "speed", "attack_speed",
            "intelligence", "warfare", "diplomacy", "stewardship",
            "lifespan", "critical_chance", "dodge", "scale", "stamina", "mana"
        };

        public static bool IsValidTraitId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length < 3 || id.Length > 48) return false;
            if (!(id[0] >= 'a' && id[0] <= 'z')) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        public static string NormalizeGroup(string groupId)
        {
            if (!string.IsNullOrEmpty(groupId) && ValidGroups.Contains(groupId))
                return groupId;
            return "special";
        }

        public static double ClampChance(double chance)
        {
            if (double.IsNaN(chance) || double.IsInfinity(chance) || chance <= 0.0) return 0.0;
            if (chance >= 1.0) return 1.0;
            return chance;
        }

        public static bool TrySanitize(CustomTraitSpec raw, out CustomTraitSpec clean)
        {
            clean = null;
            if (raw == null || !raw.Enabled) return false;
            string id = (raw.Id ?? "").Trim();
            if (!IsValidTraitId(id)) return false;

            var spec = new CustomTraitSpec
            {
                Id = id,
                Enabled = true,
                Name = string.IsNullOrWhiteSpace(raw.Name) ? id : raw.Name.Trim(),
                Description = string.IsNullOrWhiteSpace(raw.Description) ? "Custom inheritable trait." : raw.Description.Trim(),
                GroupId = NormalizeGroup((raw.GroupId ?? "").Trim()),
                IconFromTrait = string.IsNullOrWhiteSpace(raw.IconFromTrait) ? "ambitious" : raw.IconFromTrait.Trim(),
                BirthChance = ClampChance(raw.BirthChance),
                InheritChance = ClampChance(raw.InheritChance)
            };

            if (raw.Opposites != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string opp in raw.Opposites)
                {
                    if (string.IsNullOrWhiteSpace(opp)) continue;
                    string key = opp.Trim();
                    if (key == id || !seen.Add(key)) continue;
                    spec.Opposites.Add(key);
                }
            }

            if (raw.Stats != null)
            {
                foreach (var kv in raw.Stats)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || !AllowedStats.Contains(kv.Key)) continue;
                    if (float.IsNaN(kv.Value) || float.IsInfinity(kv.Value) || kv.Value == 0f) continue;
                    float bounded = Math.Max(-MaxAbsStatValue, Math.Min(MaxAbsStatValue, kv.Value));
                    spec.Stats[kv.Key] = bounded;
                }
            }

            clean = spec;
            return true;
        }

        // Combined inheritance probability for 1 or 2 carrier parents:
        // 1 parent -> p; 2 parents -> 1 - (1 - p)^2.
        public static double CombinedInheritProbability(double inheritChance, int parentsWithTrait)
        {
            double p = ClampChance(inheritChance);
            if (parentsWithTrait <= 0 || p <= 0.0) return 0.0;
            if (parentsWithTrait == 1) return p;
            double miss = 1.0 - p;
            return 1.0 - (miss * miss);
        }

        public static bool Roll(double probability, double sampleZeroToOne)
        {
            double p = ClampChance(probability);
            if (p <= 0.0) return false;
            if (p >= 1.0) return true;
            return sampleZeroToOne >= 0.0 && sampleZeroToOne < p;
        }
    }
}

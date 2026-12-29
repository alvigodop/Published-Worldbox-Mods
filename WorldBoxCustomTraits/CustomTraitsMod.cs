using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.General;
using Newtonsoft.Json.Linq;

namespace DivineDynasties.CustomTraits
{
    public static class CustomTraitsObservation
    {
        private static MapStats epoch;
        private static AccessTools.FieldRef<MapBox, MapStats> worldStatsRef;
        private static int naturalEmergences, inheritedGrants;

        private static void EnsureEpoch()
        {
            if (worldStatsRef == null)
                worldStatsRef = AccessTools.FieldRefAccess<MapBox, MapStats>("map_stats");
            var cur = World.world == null || worldStatsRef == null ? null : worldStatsRef(World.world);
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                naturalEmergences = inheritedGrants = 0;
            }
        }

        internal static void CountNatural() { EnsureEpoch(); naturalEmergences++; }
        internal static void CountInherited() { EnsureEpoch(); inheritedGrants++; }

        public static void Snapshot(
            out int registeredCount, out int naturalCount, out int inheritedCount, out string[] registeredIds)
        {
            EnsureEpoch();
            registeredIds = CustomTraitsMod.RegisteredIds();
            registeredCount = registeredIds.Length;
            naturalCount = naturalEmergences;
            inheritedCount = inheritedGrants;
        }
    }

    public sealed class CustomTraitsMod : BasicMod<CustomTraitsMod>
    {
        private const string Owner = "driftai.worldbox.custom-traits";
        private static readonly List<CustomTraitSpec> registered = new List<CustomTraitSpec>();
        private static bool birthPatched;

        internal static string[] RegisteredIds()
        {
            var ids = new string[registered.Count];
            for (int i = 0; i < registered.Count; i++) ids[i] = registered[i].Id;
            return ids;
        }

        protected override void OnModLoad()
        {
            registered.Clear();
            string folder = GetDeclaration()?.FolderPath;
            var specs = LoadSpecs(folder);
            int added = RegisterIntoNativeLibrary(specs);
            if (!birthPatched)
            {
                var harmony = new Harmony(Owner);
                var makeBaby = AccessTools.DeclaredMethod(typeof(BabyMaker), "makeBaby",
                    new[] { typeof(Actor), typeof(Actor), typeof(ActorSex), typeof(bool), typeof(int), typeof(WorldTile), typeof(bool), typeof(bool) });
                if (makeBaby == null)
                {
                    foreach (var m in AccessTools.GetDeclaredMethods(typeof(BabyMaker)))
                    {
                        if (m.Name == "makeBaby" && m.ReturnType == typeof(Actor))
                        {
                            makeBaby = m;
                            break;
                        }
                    }
                }
                if (makeBaby != null)
                {
                    harmony.Patch(makeBaby, postfix: new HarmonyMethod(typeof(CustomTraitsMod), nameof(AfterMakeBaby)));
                    birthPatched = true;
                }
            }
            LogInfo("[CustomTraits] Registered " + added + " custom inheritable trait(s).");
        }

        private static List<CustomTraitSpec> LoadSpecs(string folder)
        {
            var byId = new Dictionary<string, CustomTraitSpec>(StringComparer.Ordinal);
            var order = new List<string>();
            if (string.IsNullOrEmpty(folder)) return new List<CustomTraitSpec>();

            // Load bundled definitions first, then optional custom_traits.user.json overrides.
            string[] candidates =
            {
                Path.Combine(folder, "custom_traits.json"),
                Path.Combine(folder, "custom_traits.user.json")
            };
            foreach (string path in candidates)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var root = JObject.Parse(File.ReadAllText(path));
                    var arr = root["traits"] as JArray;
                    if (arr == null) continue;
                    foreach (var token in arr)
                    {
                        if (!(token is JObject obj)) continue;
                        var raw = ParseSpec(obj);
                        if (!raw.Enabled)
                        {
                            if (!string.IsNullOrWhiteSpace(raw.Id)) byId.Remove(raw.Id.Trim());
                            continue;
                        }
                        if (!CustomTraitRules.TrySanitize(raw, out var clean)) continue;
                        if (!byId.ContainsKey(clean.Id))
                        {
                            if (byId.Count >= CustomTraitRules.MaxCustomTraits) break;
                            order.Add(clean.Id);
                        }
                        byId[clean.Id] = clean;
                    }
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[CustomTraits] Could not parse " + Path.GetFileName(path) + ": " + ex.Message);
                }
            }

            var result = new List<CustomTraitSpec>(byId.Count);
            foreach (string id in order)
                if (byId.TryGetValue(id, out var spec)) result.Add(spec);
            return result;
        }

        private static CustomTraitSpec ParseSpec(JObject obj)
        {
            var spec = new CustomTraitSpec
            {
                Id = obj.Value<string>("id") ?? "",
                Enabled = obj["enabled"] == null || obj.Value<bool>("enabled"),
                Name = obj.Value<string>("name") ?? "",
                Description = obj.Value<string>("description") ?? "",
                GroupId = obj.Value<string>("group_id") ?? "special",
                IconFromTrait = obj.Value<string>("icon_from_trait") ?? "ambitious",
                BirthChance = obj["birth_chance"] != null ? obj.Value<double>("birth_chance") : 0.0,
                InheritChance = obj["inherit_chance"] != null ? obj.Value<double>("inherit_chance") : 0.0
            };
            if (obj["opposites"] is JArray opps)
            {
                foreach (var o in opps)
                {
                    string s = o?.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) spec.Opposites.Add(s);
                }
            }
            if (obj["stats"] is JObject stats)
            {
                foreach (var prop in stats.Properties())
                {
                    if (prop.Value != null && (prop.Value.Type == JTokenType.Float || prop.Value.Type == JTokenType.Integer))
                        spec.Stats[prop.Name] = prop.Value.Value<float>();
                }
            }
            return spec;
        }

        private static int RegisterIntoNativeLibrary(List<CustomTraitSpec> specs)
        {
            var library = AssetManager.traits;
            if (library == null || specs == null || specs.Count == 0) return 0;

            int count = 0;
            foreach (var spec in specs)
            {
                if (library.has(spec.Id))
                {
                    registered.Add(spec);
                    continue;
                }
                var iconDonor = library.get(spec.IconFromTrait) ?? library.get("ambitious");
                string iconPath = iconDonor != null && !string.IsNullOrEmpty(iconDonor.path_icon)
                    ? iconDonor.path_icon : "ui/Icons/iconTraits";

                var trait = new ActorTrait
                {
                    id = spec.Id,
                    group_id = spec.GroupId,
                    path_icon = iconPath,
                    can_be_given = true,
                    can_be_removed = true,
                    unlocked_with_achievement = false,
                    needs_to_be_explored = false,
                    show_for_unlockables_ui = false,
                    // Birth & inheritance probabilities are applied deterministically in AfterMakeBaby
                    // so exact fractional chances work reliably alongside GeneticsPlus and MetaRules.
                    rate_birth = 0,
                    rate_inherit = 0,
                    base_stats = new BaseStats(),
                    opposite_list = spec.Opposites.Count > 0 ? new List<string>(spec.Opposites) : null
                };
                foreach (var kv in spec.Stats)
                    trait.base_stats[kv.Key] = kv.Value;

                library.add(trait);
                RegisterLocale("trait_" + spec.Id, spec.Name);
                RegisterLocale("trait_" + spec.Id + "_info", spec.Description);
                registered.Add(spec);
                count++;
            }

            // Wire bidirectional opposite_traits sets so vanilla & MetaRules conflict checks see them.
            foreach (var spec in specs)
            {
                var trait = library.get(spec.Id);
                if (trait == null || spec.Opposites.Count == 0) continue;
                if (trait.opposite_traits == null) trait.opposite_traits = new HashSet<ActorTrait>();
                foreach (string oppId in spec.Opposites)
                {
                    var other = library.get(oppId);
                    if (other == null || ReferenceEquals(other, trait)) continue;
                    trait.opposite_traits.Add(other);
                    if (other.opposite_traits == null) other.opposite_traits = new HashSet<ActorTrait>();
                    other.opposite_traits.Add(trait);
                }
            }

            return count;
        }

        private static void RegisterLocale(string key, string value)
        {
            LM.Add("en", key, value);
            if (LocalizedTextManager.instance != null)
                LM.AddToCurrentLocale(key, value);
        }

        private static void AfterMakeBaby(Actor __result, Actor pParent1, Actor pParent2)
        {
            if (__result == null || !__result.isAlive() || registered.Count == 0 || AssetManager.traits == null)
                return;
            try
            {
                for (int i = 0; i < registered.Count; i++)
                {
                    var spec = registered[i];
                    var trait = AssetManager.traits.get(spec.Id);
                    if (trait == null || __result.hasTrait(trait) || HasOpposite(__result, trait))
                        continue;

                    int carriers = 0;
                    if (pParent1 != null && pParent1.hasTrait(trait)) carriers++;
                    if (pParent2 != null && !ReferenceEquals(pParent2, pParent1) && pParent2.hasTrait(trait)) carriers++;

                    if (carriers > 0)
                    {
                        double p = CustomTraitRules.CombinedInheritProbability(spec.InheritChance, carriers);
                        if (CustomTraitRules.Roll(p, Randy.random()))
                        {
                            if (__result.addTrait(trait, false))
                                CustomTraitsObservation.CountInherited();
                            continue;
                        }
                    }

                    if (spec.BirthChance > 0.0 && CustomTraitRules.Roll(spec.BirthChance, Randy.random()))
                    {
                        if (__result.addTrait(trait, false))
                            CustomTraitsObservation.CountNatural();
                    }
                }
            }
            catch (Exception) { }
        }

        private static bool HasOpposite(Actor actor, ActorTrait trait)
        {
            if (actor == null || trait?.opposite_traits == null) return false;
            foreach (var opp in trait.opposite_traits)
                if (opp != null && actor.hasTrait(opp)) return true;
            return false;
        }
    }
}

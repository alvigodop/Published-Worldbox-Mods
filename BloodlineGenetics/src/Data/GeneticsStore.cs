using System.Collections.Generic;
using UnityEngine;

namespace GeneticsPlus.Data
{
    public static class GeneticsStore
    {
        public const string KEY_PREFIX = "gp_chance_";
        public const string FLAG_PROPAGATE = "gp_propagate";

        public static bool GetPropagate(Actor actor)
        {
            if (actor?.data == null) return false;
            actor.data.get(FLAG_PROPAGATE, out bool v, false);
            return v;
        }

        public static void SetPropagate(Actor actor, bool value)
        {
            if (actor?.data == null) return;
            actor.data.set(FLAG_PROPAGATE, value);
        }

        public static void CopyChancesMaxMerge(Actor source, Actor target)
        {
            if (source?.data?.custom_data_float == null || target?.data == null) return;
            var srcContainer = source.data.custom_data_float;
            var dstContainer = target.data.custom_data_float;
            foreach (string key in srcContainer.Keys)
            {
                if (key == null || !key.StartsWith(KEY_PREFIX)) continue;
                if (!srcContainer.TryGetValue(key, out float srcVal)) continue;
                float dstVal;
                if (dstContainer != null && dstContainer.TryGetValue(key, out dstVal))
                {
                    if (srcVal > dstVal) target.data.set(key, srcVal);
                }
                else
                {
                    target.data.set(key, srcVal);
                }
            }
        }

        public static float GetChance(Actor actor, string traitId, float fallback)
        {
            if (actor == null || actor.data == null) return fallback;
            actor.data.get(KEY_PREFIX + traitId, out float chance, fallback);
            return chance;
        }

        public static bool HasChance(Actor actor, string traitId)
        {
            if (actor == null || actor.data == null) return false;
            var c = actor.data.custom_data_float;
            return c != null && c.TryGetValue(KEY_PREFIX + traitId, out _);
        }

        public static void SetChance(Actor actor, string traitId, float chance)
        {
            if (actor == null || actor.data == null) return;
            actor.data.set(KEY_PREFIX + traitId, Mathf.Clamp01(chance));
        }

        public static void ClearChance(Actor actor, string traitId)
        {
            if (actor == null || actor.data == null) return;
            actor.data.custom_data_float?.Remove(KEY_PREFIX + traitId);
        }

        public static void ClearAll(Actor actor)
        {
            if (actor == null || actor.data == null || actor.data.custom_data_float == null) return;
            var toRemove = new List<string>();
            foreach (string k in actor.data.custom_data_float.Keys)
            {
                if (k != null && k.StartsWith(KEY_PREFIX)) toRemove.Add(k);
            }
            foreach (string k in toRemove) actor.data.custom_data_float.Remove(k);
        }

        public static IEnumerable<KeyValuePair<string, float>> Enumerate(Actor actor)
        {
            if (actor == null || actor.data == null || actor.data.custom_data_float == null) yield break;
            foreach (string key in actor.data.custom_data_float.Keys)
            {
                if (key == null || !key.StartsWith(KEY_PREFIX)) continue;
                if (actor.data.custom_data_float.TryGetValue(key, out float val))
                {
                    yield return new KeyValuePair<string, float>(key.Substring(KEY_PREFIX.Length), val);
                }
            }
        }
    }

    public sealed class BirthRequirement
    {
        // Parent and newborn conditions are evaluated before any custom birth effects.
        public bool Newborn;
        public bool Negated;
        public string Kind = "Trait";
        public string Trait;
        public long Id;
        public string Label;
    }

    public sealed class BirthDeclaration
    {
        public string Kind;
        public long Id;
        public string Label;
    }

    public sealed class BirthPolicy
    {
        public int Version = 1;
        public List<BirthRequirement> Requirements = new List<BirthRequirement>();
        public List<BirthDeclaration> Declarations = new List<BirthDeclaration>();
        public List<string> TraitDeclarations = new List<string>();

        // Keep legacy policy JSON unchanged until it uses a trait declaration.
        public bool ShouldSerializeTraitDeclarations() => TraitDeclarations.Count > 0;
    }

    public sealed class PolicyContribution
    {
        public long ParentId;
        public bool Propagate;
        public BirthPolicy Policy;
    }

    public static class BirthPolicyLogic
    {
        public const int TraitDeclarationLimit = 24;
        static readonly string[] DeclarationOrder = { "Subspecies", "Clan", "Culture", "Religion", "Language" };
        public static IReadOnlyList<string> DeclarationKinds => DeclarationOrder;
        public static bool CanDeclare(string kind) => System.Array.IndexOf(DeclarationOrder, kind) >= 0;

        public static bool Valid(BirthPolicy policy)
        {
            if (policy == null || policy.Version != 1 || policy.Requirements == null || policy.Declarations == null
                || policy.Requirements.Count > 24 || policy.Declarations.Count > DeclarationOrder.Length ||
                policy.TraitDeclarations == null || policy.TraitDeclarations.Count > TraitDeclarationLimit) return false;
            var traitIds = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (string id in policy.TraitDeclarations)
                if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || !traitIds.Add(id)) return false;
            foreach (BirthRequirement requirement in policy.Requirements)
                if (requirement == null || (requirement.Label?.Length ?? 0) > 160 ||
                    (requirement.Kind == "Trait" ? string.IsNullOrEmpty(requirement.Trait) || requirement.Trait.Length > 128
                        : requirement.Id <= 0 || (!CanDeclare(requirement.Kind) && requirement.Kind != "Kingdom"
                            && requirement.Kind != "City" && requirement.Kind != "Family" && requirement.Kind != "Bloodline")))
                    return false;
            var declared = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (BirthDeclaration declaration in policy.Declarations)
                if (declaration == null || declaration.Id <= 0 || !CanDeclare(declaration.Kind)
                    || (declaration.Label?.Length ?? 0) > 160 || !declared.Add(declaration.Kind)) return false;
            return true;
        }

        public static bool Allows(BirthPolicy policy, System.Func<BirthRequirement, bool> test)
        {
            if (!Valid(policy)) return false;
            foreach (BirthRequirement requirement in policy.Requirements)
                if (!test(requirement)) return false;
            return true;
        }

        // The first contributing parent by stable actor ID owns each contested group slot.
        public static List<BirthDeclaration> Declarations(List<PolicyContribution> eligible)
        {
            var chosen = new Dictionary<string, PolicyContribution>(System.StringComparer.Ordinal);
            var values = new Dictionary<string, BirthDeclaration>(System.StringComparer.Ordinal);
            foreach (PolicyContribution source in eligible)
            {
                foreach (BirthDeclaration declaration in source.Policy.Declarations)
                {
                    if (chosen.TryGetValue(declaration.Kind, out PolicyContribution previous)
                        && previous.ParentId <= source.ParentId) continue;
                    chosen[declaration.Kind] = source;
                    values[declaration.Kind] = declaration;
                }
            }
            var ordered = new List<BirthDeclaration>();
            foreach (string kind in DeclarationOrder)
                if (values.TryGetValue(kind, out BirthDeclaration declaration)) ordered.Add(declaration);
            return ordered;
        }

        public static bool HasRules(BirthPolicy policy) =>
            policy.Requirements.Count > 0 || policy.Declarations.Count > 0 || policy.TraitDeclarations.Count > 0;

        public static List<string> TraitsToDeclare(List<PolicyContribution> eligible)
        {
            var ordered = new List<PolicyContribution>(eligible);
            ordered.Sort((first, second) => first.ParentId.CompareTo(second.ParentId));
            var seen = new HashSet<string>(System.StringComparer.Ordinal);
            var traits = new List<string>();
            foreach (PolicyContribution source in ordered)
                foreach (string id in source.Policy.TraitDeclarations)
                    if (seen.Add(id)) traits.Add(id);
            return traits;
        }

        public static PolicyContribution InheritableRules(List<PolicyContribution> eligible)
        {
            PolicyContribution winner = null;
            foreach (PolicyContribution source in eligible)
            {
                if (!source.Propagate || !HasRules(source.Policy)) continue;
                if (winner == null || source.ParentId < winner.ParentId) winner = source;
            }
            return winner;
        }

        public static bool Roll(float chance, System.Func<float, bool> random)
        {
            if (!(chance > 0f)) return false;
            return chance >= 1f || random(chance);
        }
    }

    internal static class BirthPolicyStore
    {
        const string Key = "gp_birth_policy_v1";
        const string Processed = "gp_birth_policy_applied_v1";
        internal static readonly Newtonsoft.Json.JsonSerializerSettings Json = new Newtonsoft.Json.JsonSerializerSettings
        {
            TypeNameHandling = Newtonsoft.Json.TypeNameHandling.None,
            MetadataPropertyHandling = Newtonsoft.Json.MetadataPropertyHandling.Ignore,
            MaxDepth = 10
        };

        internal static BirthPolicy Read(Actor actor)
        {
            if (actor?.data == null) return null;
            actor.data.get(Key, out string raw, "");
            if (string.IsNullOrEmpty(raw)) return new BirthPolicy();
            if (raw.Length > 16000) return null;
            try
            {
                var policy = Newtonsoft.Json.JsonConvert.DeserializeObject<BirthPolicy>(raw, Json);
                return BirthPolicyLogic.Valid(policy) ? policy : null;
            }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }

        internal static void Save(Actor actor, BirthPolicy policy)
        {
            if (actor?.data == null || !BirthPolicyLogic.Valid(policy)) return;
            if (!BirthPolicyLogic.HasRules(policy))
            {
                actor.data.custom_data_string?.Remove(Key);
                return;
            }
            string raw = Newtonsoft.Json.JsonConvert.SerializeObject(policy, Json);
            if (raw.Length <= 16000) actor.data.set(Key, raw);
        }

        internal static bool MarkOnce(Actor actor)
        {
            if (actor?.data == null) return false;
            actor.data.get(Processed, out bool processed, false);
            if (processed) return false;
            actor.data.set(Processed, true);
            return true;
        }
    }

    public sealed class BloodlineRecord
    {
        public long Founder;
        public string Name;
        public string Race;
        public string Portrait;
    }

    public sealed class GenealogicalLink
    {
        public long Id, Parent1, Parent2;
        public string Race;
    }

    public static class BloodlineGenealogy
    {
        public static HashSet<long> Descendants(long founder, string race, IEnumerable<GenealogicalLink> people)
        {
            var result = new HashSet<long>();
            if (founder <= 0 || string.IsNullOrEmpty(race)) return result;
            var children = new Dictionary<long, List<long>>();
            foreach (GenealogicalLink person in people)
            {
                if (person == null || person.Id <= 0 || person.Race != race) continue;
                Link(person.Parent1, person.Id, children);
                if (person.Parent2 != person.Parent1) Link(person.Parent2, person.Id, children);
            }
            var queue = new Queue<long>();
            result.Add(founder);
            queue.Enqueue(founder);
            while (queue.Count > 0)
            {
                if (!children.TryGetValue(queue.Dequeue(), out List<long> entries)) continue;
                foreach (long id in entries) if (result.Add(id)) queue.Enqueue(id);
            }
            return result;
        }

        static void Link(long parent, long child, Dictionary<long, List<long>> children)
        {
            if (parent <= 0 || parent == child) return;
            if (!children.TryGetValue(parent, out List<long> ids))
                children[parent] = ids = new List<long>();
            ids.Add(child);
        }
    }

    internal static class Bloodlines
    {
        const string WorldKey = "gp_bloodline_catalog_v1";
        const string ActorKey = "gp_bloodline_memberships_v1";
        const int MaxFounders = 128;
        static readonly Dictionary<long, BloodlineRecord> Catalog = new Dictionary<long, BloodlineRecord>();
        static readonly Dictionary<long, Sprite> Icons = new Dictionary<long, Sprite>();
        static MapStats _world;
        static bool _valid;
        static bool _reportedPortraitFailure;

        internal static string Race(Actor actor)
        {
            return actor?.subspecies?.data?.species_id ?? actor?.asset?.id ?? actor?.data?.asset_id;
        }

        static void Bind()
        {
            MapStats current = World.world?.map_stats;
            if (ReferenceEquals(_world, current)) return;
            _world = current;
            Catalog.Clear();
            foreach (Sprite sprite in Icons.Values)
            {
                if (sprite == null) continue;
                Texture2D texture = sprite.texture;
                UnityEngine.Object.Destroy(sprite);
                if (texture != null) UnityEngine.Object.Destroy(texture);
            }
            Icons.Clear();
            _valid = current != null;
            if (!_valid || current.custom_data == null) return;
            current.custom_data.get(WorldKey, out string raw, "");
            if (string.IsNullOrEmpty(raw)) return;
            try
            {
                if (raw.Length > 2000000) throw new System.InvalidOperationException("Oversized bloodline archive");
                var rows = Newtonsoft.Json.JsonConvert.DeserializeObject<List<BloodlineRecord>>(raw, BirthPolicyStore.Json);
                if (rows == null || rows.Count > MaxFounders) throw new System.InvalidOperationException("Unsupported bloodline archive");
                foreach (BloodlineRecord row in rows)
                {
                    if (row == null || row.Founder <= 0 || Catalog.ContainsKey(row.Founder) ||
                        string.IsNullOrEmpty(row.Name) || row.Name.Length > 160 ||
                        string.IsNullOrEmpty(row.Race) || row.Race.Length > 128 || (row.Portrait?.Length ?? 0) > 13000)
                        throw new System.InvalidOperationException("Invalid bloodline record");
                    Catalog.Add(row.Founder, row);
                }
            }
            catch (System.Exception error)
            {
                Catalog.Clear();
                _valid = false;
                Debug.LogWarning(GeneticsPlusMain.LOG_TAG + " Bloodline catalog: " + error.GetBaseException().Message);
            }
        }

        internal static bool TryGet(long founder, out BloodlineRecord group)
        {
            Bind();
            return Catalog.TryGetValue(founder, out group);
        }

        internal static List<BloodlineRecord> Groups(string race)
        {
            Bind();
            var result = new List<BloodlineRecord>();
            foreach (BloodlineRecord group in Catalog.Values)
                if (group.Race == race) result.Add(group);
            result.Sort((a, b) => a.Founder.CompareTo(b.Founder));
            return result;
        }

        internal static HashSet<long> Membership(Actor actor)
        {
            Bind();
            var result = new HashSet<long>();
            if (actor?.data == null || !_valid) return result;
            string race = Race(actor);
            if (Catalog.TryGetValue(actor.data.id, out BloodlineRecord created) && created.Race == race)
                result.Add(created.Founder);
            actor.data.get(ActorKey, out string raw, "");
            if (string.IsNullOrEmpty(raw) || raw.Length > 2700) return result;
            foreach (string segment in raw.Split(','))
                if (long.TryParse(segment, out long id) && Catalog.TryGetValue(id, out BloodlineRecord line) && line.Race == race)
                    result.Add(id);
            return result;
        }

        internal static bool Has(Actor actor, long founder) => Membership(actor).Contains(founder);

        internal static HashSet<long> Inherited(Actor child, Actor first, Actor second)
        {
            var result = new HashSet<long>();
            if (child?.data == null) return result;
            string race = Race(child);
            foreach (Actor parent in new[] { first, second })
            {
                if (parent?.data == null || parent.data.id <= 0 || parent.data.id == child.data.id || Race(parent) != race ||
                    (child.data.parent_id_1 != parent.data.id && child.data.parent_id_2 != parent.data.id)) continue;
                result.UnionWith(Membership(parent));
            }
            return result;
        }

        internal static void ApplyInherited(Actor actor, HashSet<long> inherited)
        {
            if (inherited.Count == 0) return;
            inherited.UnionWith(Membership(actor));
            var ordered = new List<long>(inherited);
            ordered.Sort();
            actor.data.set(ActorKey, string.Join(",", ordered));
        }

        internal static BloodlineRecord Found(Actor actor)
        {
            Bind();
            if (!_valid || actor?.data == null || actor.data.id <= 0 || !actor.isAlive()) return null;
            if (Catalog.TryGetValue(actor.data.id, out BloodlineRecord existing)) return existing;
            string race = Race(actor);
            if (Catalog.Count >= MaxFounders || string.IsNullOrEmpty(race) || race.Length > 128) return null;
            string name = actor.getName();
            if (string.IsNullOrEmpty(name)) name = "Creature " + actor.data.id;
            if (name.Length > 135) name = name.Substring(0, 135);
            var group = new BloodlineRecord
            {
                Founder = actor.data.id,
                Name = name + " Bloodline",
                Race = race,
                Portrait = CapturePortrait(actor)
            };

            var available = Links();
            var descendants = BloodlineGenealogy.Descendants(group.Founder, race, available.Values);
            var rows = new List<BloodlineRecord>(Catalog.Values) { group };
            string raw = Newtonsoft.Json.JsonConvert.SerializeObject(rows, BirthPolicyStore.Json);
            if (raw.Length > 2000000) return null;
            if (_world.custom_data == null) _world.custom_data = new SaveCustomData();
            _world.custom_data.set(WorldKey, raw);
            Catalog.Add(group.Founder, group);

            foreach (long id in descendants)
            {
                Actor relative = World.world?.units?.get(id);
                if (relative?.data == null || !relative.isAlive() || Race(relative) != race) continue;
                ApplyInherited(relative, new HashSet<long> { group.Founder });
            }
            return group;
        }

        static Dictionary<long, GenealogicalLink> Links()
        {
            var links = new Dictionary<long, GenealogicalLink>();
            // Read only the stable Lineage fields, without deserializing portraits or stats.
            if (_world?.custom_data != null)
            {
                _world.custom_data.get("lineage_v1", out string raw, "");
                if (!string.IsNullOrEmpty(raw))
                {
                    using (var reader = new System.IO.StringReader(raw))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            string[] fields = line.Split(new[] { '\u001f' }, 9);
                            if (fields.Length < 8 || !long.TryParse(fields[0], out long id) || id <= 0 ||
                                !long.TryParse(fields[6], out long parent1) || !long.TryParse(fields[7], out long parent2)) continue;
                            links[id] = new GenealogicalLink { Id = id, Parent1 = parent1, Parent2 = parent2, Race = fields[3] };
                        }
                    }
                }
            }
            MergeUnsavedHistory(links);
            if (World.world?.units?.dict != null)
                foreach (Actor actor in World.world.units.dict.Values)
                    if (actor?.data != null && actor.isAlive() && actor.data.id > 0)
                        links[actor.data.id] = new GenealogicalLink
                        {
                            Id = actor.data.id, Parent1 = actor.data.parent_id_1,
                            Parent2 = actor.data.parent_id_2, Race = Race(actor)
                        };
            return links;
        }

        static void MergeUnsavedHistory(Dictionary<long, GenealogicalLink> links)
        {
            try
            {
                var registry = HarmonyLib.AccessTools.TypeByName("Lineage.LineageRegistry");
                registry?.GetMethod("EnsureCurrentWorld", StaticMethods)?.Invoke(null, null);
                var dead = registry?.GetProperty("DeadRecords", StaticMethods)?.GetValue(null) as System.Collections.IDictionary;
                if (dead == null || dead.Count == 0) return;
                System.Reflection.FieldInfo id = null, parent1 = null, parent2 = null, race = null;
                foreach (object actor in dead.Values)
                {
                    if (actor == null) continue;
                    if (id == null)
                    {
                        var type = actor.GetType();
                        id = type.GetField("id");
                        parent1 = type.GetField("p1");
                        parent2 = type.GetField("p2");
                        race = type.GetField("assetId");
                        if (id == null || parent1 == null || parent2 == null || race == null) return;
                    }
                    long key = (long)id.GetValue(actor);
                    if (key <= 0) continue;
                    links[key] = new GenealogicalLink
                    {
                        Id = key, Parent1 = (long)parent1.GetValue(actor), Parent2 = (long)parent2.GetValue(actor),
                        Race = race.GetValue(actor) as string
                    };
                }
            }
            catch (System.Exception error)
            {
                Debug.LogWarning(GeneticsPlusMain.LOG_TAG + " In-memory Lineage genealogy: " + error.GetBaseException().Message);
            }
        }

        const System.Reflection.BindingFlags StaticMethods =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;

        static string CapturePortrait(Actor actor)
        {
            try
            {
                var renderer = HarmonyLib.AccessTools.TypeByName("Lineage.LineagePortrait");
                var archive = HarmonyLib.AccessTools.TypeByName("Lineage.ArchivedPortrait");
                var draw = renderer?.GetMethod("FromActor", StaticMethods, null, new[] { typeof(Actor) }, null);
                var sprite = draw?.Invoke(null, new object[] { actor }) as Sprite;
                if (sprite == null || archive == null) return null;

                // Recent Lineage builds expose a capture outcome as an out parameter.
                // Resolve the exact signature rather than relying on a name-only lookup.
                var save = archive.GetMethod("Capture", StaticMethods, null,
                    new[] { typeof(Sprite), typeof(string).MakeByRefType() }, null);
                if (save != null)
                    return save.Invoke(null, new object[] { sprite, null }) as string;

                // Retain compatibility with Lineage builds predating capture diagnostics.
                save = archive.GetMethod("Capture", StaticMethods, null, new[] { typeof(Sprite) }, null);
                return save?.Invoke(null, new object[] { sprite }) as string;
            }
            catch (System.Exception error) { ReportPortrait(error); return null; }
        }

        internal static Sprite Icon(BloodlineRecord group)
        {
            Bind();
            if (Icons.TryGetValue(group.Founder, out Sprite saved) && saved != null) return saved;
            if (!string.IsNullOrEmpty(group.Portrait))
            {
                Texture2D texture = null;
                try
                {
                    var decoder = HarmonyLib.AccessTools.TypeByName("Lineage.PortraitRecord")?.GetMethod("Decode", StaticMethods);
                    var parameters = new object[] { group.Portrait, 0, 0, null };
                    if (decoder != null && (bool)decoder.Invoke(null, parameters))
                    {
                        int width = (int)parameters[1], height = (int)parameters[2];
                        byte[] pixels = (byte[])parameters[3];
                        if (width > 0 && width <= 48 && height > 0 && height <= 48 && pixels?.Length == width * height * 4)
                        {
                            texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                            texture.filterMode = FilterMode.Point;
                            texture.LoadRawTextureData(pixels);
                            texture.Apply(false, true);
                            Sprite icon = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
                            if (icon != null)
                            {
                                Icons[group.Founder] = icon;
                                texture = null;
                                return icon;
                            }
                        }
                    }
                }
                catch (System.Exception error) { ReportPortrait(error); }
                finally { if (texture != null) UnityEngine.Object.Destroy(texture); }
            }
            ActorAsset asset = AssetManager.actor_library?.get(group.Race);
            return asset?.getSpriteIcon() ?? asset?.getSprite();
        }

        static void ReportPortrait(System.Exception error)
        {
            if (_reportedPortraitFailure) return;
            _reportedPortraitFailure = true;
            Debug.LogWarning(GeneticsPlusMain.LOG_TAG + " Founder portrait: " + error.GetBaseException().Message);
        }
    }
}

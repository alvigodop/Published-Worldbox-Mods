using System;
using System.Collections.Generic;
using GeneticsPlus.Data;
using HarmonyLib;
using UnityEngine;

namespace GeneticsPlus.Patches
{
    [HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.makeBaby))]
    public static class GeneticsBirthPatch
    {
        [HarmonyPostfix]
        static void Postfix(Actor __result, Actor pParent1, Actor pParent2, bool pCloneTraits)
        {
            if (__result?.data == null || !__result.isAlive()) return;
            try
            {
                Apply(__result, pParent1, pParent2, pCloneTraits || (pParent1?.hasSubspeciesTrait("genetic_mirror") ?? false));
            }
            catch (Exception error)
            {
                // Keep a failed custom effect from interrupting a completed native birth.
                if (!_reportedBirthFailure)
                {
                    _reportedBirthFailure = true;
                    Debug.LogWarning(GeneticsPlusMain.LOG_TAG + " Birth policies: " + error.GetBaseException().Message);
                }
            }
        }

        static bool _reportedBirthFailure;

        static void Apply(Actor child, Actor first, Actor second, bool clone)
        {
            if (first == second) second = null;
            var parents = new List<Actor>(2);
            if (first?.data != null && first.data.id > 0) parents.Add(first);
            if (!clone && second?.data != null && second.data.id > 0) parents.Add(second);
            parents.Sort((a, b) => a.data.id.CompareTo(b.data.id));

            // Membership records real ancestry, independent of the optional reproductive policy.
            var inheritedLines = Bloodlines.Inherited(child, first, second);
            var eligibleActors = new List<Actor>(2);
            var eligiblePolicies = new List<PolicyContribution>(2);
            foreach (Actor parent in parents)
            {
                BirthPolicy policy = BirthPolicyStore.Read(parent);
                bool auto = GeneticsStore.GetPropagate(parent);
                if (!HasSettings(parent, policy, auto)) continue;
                if (!BirthPolicyLogic.Allows(policy, condition =>
                {
                    if (condition.Newborn && condition.Kind == "Bloodline")
                        return Bloodlines.TryGet(condition.Id, out _) && inheritedLines.Contains(condition.Id) != condition.Negated;
                    return MetaPolicyBridge.Matches(condition.Newborn ? child : parent, condition);
                })) continue;
                eligibleActors.Add(parent);
                eligiblePolicies.Add(new PolicyContribution { ParentId = parent.data.id, Propagate = auto, Policy = policy });
            }
            if (inheritedLines.Count == 0 && eligiblePolicies.Count == 0) return;
            if (!BirthPolicyStore.MarkOnce(child)) return;
            Bloodlines.ApplyInherited(child, inheritedLines);

            for (int index = 0; index < eligibleActors.Count; index++)
            {
                Actor parent = eligibleActors[index];
                ApplyChances(child, parent);
                if (!eligiblePolicies[index].Propagate) continue;
                GeneticsStore.CopyChancesMaxMerge(parent, child);
                GeneticsStore.SetPropagate(child, true);
            }

            PolicyContribution inheritable = BirthPolicyLogic.InheritableRules(eligiblePolicies);
            if (inheritable != null) BirthPolicyStore.Save(child, inheritable.Policy);
            var denied = new List<string>();
            // Group admission can depend on traits, so apply these before joining declared groups.
            foreach (string trait in BirthPolicyLogic.TraitsToDeclare(eligiblePolicies))
            {
                string failure = MetaPolicyBridge.DeclareTrait(child, trait);
                if (failure != null) denied.Add("Trait · " + trait + " · " + failure);
            }
            foreach (BirthDeclaration effect in BirthPolicyLogic.Declarations(eligiblePolicies))
            {
                string failure = MetaPolicyBridge.Declare(child, effect);
                if (failure != null) denied.Add(effect.Kind + " · " + failure.Replace('_', ' '));
            }
            if (denied.Count > 0) child.data.set("gp_birth_policy_last_refusals", string.Join("\n", denied));
        }

        static bool HasSettings(Actor actor, BirthPolicy policy, bool auto)
        {
            if (policy == null) return false;
            if (auto || BirthPolicyLogic.HasRules(policy)) return true;
            foreach (var _ in GeneticsStore.Enumerate(actor)) return true;
            return false;
        }

        static void ApplyChances(Actor child, Actor parent)
        {
            var traits = parent.getTraits();
            if (traits == null) return;
            foreach (ActorTrait trait in traits)
            {
                if (trait == null || !GeneticsStore.HasChance(parent, trait.id)) continue;
                float chance = GeneticsStore.GetChance(parent, trait.id, 0f);
                if (BirthPolicyLogic.Roll(chance, probability => Randy.randomChance(probability)))
                    child.addTrait(trait);
            }
        }
    }

    internal static class MetaPolicyBridge
    {
        static System.Type _kind, _condition, _conditionKind, _subject;
        static System.Reflection.ConstructorInfo _subjectCtor;
        static System.Reflection.MethodInfo _matches, _find, _tryAdd, _member, _why, _addTrait;
        static bool _reportedFailure;

        internal static bool Ready()
        {
            if (_matches != null && _find != null && _tryAdd != null && _member != null && _why != null && _subjectCtor != null) return true;
            var worldRules = AccessTools.TypeByName("MetaRules.Game.WorldRules");
            _kind = AccessTools.TypeByName("MetaRules.Core.MetaKind");
            _conditionKind = AccessTools.TypeByName("MetaRules.Core.ConditionKind");
            _condition = AccessTools.TypeByName("MetaRules.Core.Condition");
            _subject = AccessTools.TypeByName("MetaRules.Game.ActorSubject");
            if (worldRules == null || _kind == null || _conditionKind == null || _condition == null || _subject == null)
                return false;
            _matches = _condition.GetMethod("Matches");
            _subjectCtor = _subject.GetConstructor(new[] { typeof(Actor) });
            _addTrait = _subject.GetMethod("AddTrait", new[] { typeof(string) });
            _find = worldRules.GetMethod("Find", new[] { _kind, typeof(long) });
            var handle = AccessTools.TypeByName("MetaRules.Game.MetaHandle");
            if (handle == null) return false;
            _tryAdd = worldRules.GetMethod("TryAdd", new[] { handle, typeof(Actor) });
            _why = worldRules.GetMethod("AdditionProblem", new[] { handle, typeof(Actor) });
            _member = worldRules.GetMethod("Member", new[] { typeof(Actor), _kind });
            return _matches != null && _find != null && _tryAdd != null && _member != null && _why != null && _subjectCtor != null;
        }

        static object Kind(string kind) => System.Enum.Parse(_kind, kind);
        static object Find(string kind, long id) => _find.Invoke(null, new[] { Kind(kind), (object)id });

        static void Report(System.Exception error)
        {
            if (_reportedFailure) return;
            _reportedFailure = true;
            Debug.LogWarning(GeneticsPlusMain.LOG_TAG + " Meta Rules integration: " + error.GetBaseException().Message);
        }

        internal static bool Matches(Actor actor, BirthRequirement requirement)
        {
            if (actor?.data == null) return false;
            if (requirement.Kind == "Bloodline")
            {
                if (!Bloodlines.TryGet(requirement.Id, out _)) return false;
                return Bloodlines.Has(actor, requirement.Id) != requirement.Negated;
            }
            if (!Ready()) return false;
            try
            {
                bool trait = requirement.Kind == "Trait";
                if (trait && AssetManager.traits?.get(requirement.Trait) == null) return false;
                if (!trait && Find(requirement.Kind, requirement.Id) == null) return false;
                object condition = System.Activator.CreateInstance(_condition);
                _condition.GetField("Kind").SetValue(condition, System.Enum.Parse(_conditionKind, trait ? "Trait" : "Membership"));
                _condition.GetField("Negated").SetValue(condition, requirement.Negated);
                if (trait) _condition.GetField("Trait").SetValue(condition, requirement.Trait);
                else
                {
                    _condition.GetField("Meta").SetValue(condition, Kind(requirement.Kind));
                    _condition.GetField("MetaId").SetValue(condition, requirement.Id);
                }
                object subject = _subjectCtor.Invoke(new object[] { actor });
                return (bool)_matches.Invoke(condition, new[] { subject });
            }
            catch (System.Exception error) { Report(error); return false; }
        }

        internal static string DeclareTrait(Actor child, string id)
        {
            if (AssetManager.traits?.get(id) == null) return "Trait unavailable";
            if (child.hasTrait(id)) return null;
            if (!Ready() || _addTrait == null) return "Meta Rules trait service unavailable";
            try
            {
                object subject = _subjectCtor.Invoke(new object[] { child });
                // Reuse Meta Rules' native conflict check, including traits the game would silently remove.
                return (bool)_addTrait.Invoke(subject, new object[] { id }) ? null : "Conflicts with an existing trait";
            }
            catch (System.Exception error) { Report(error); return "Meta Rules trait service unavailable"; }
        }

        internal static string Declare(Actor child, BirthDeclaration declaration)
        {
            if (!Ready()) return "Meta Rules unavailable";
            try
            {
                object target = Find(declaration.Kind, declaration.Id);
                if (target == null) return "Destination missing";
                object existing = _member.Invoke(null, new[] { (object)child, Kind(declaration.Kind) });
                if (existing != null)
                {
                    long id = (long)existing.GetType().GetProperty("Id").GetValue(existing);
                    if (id == declaration.Id) return null;
                }
                if ((bool)_tryAdd.Invoke(null, new[] { target, (object)child })) return null;
                object refusal = _why.Invoke(null, new[] { target, (object)child });
                return refusal?.GetType().GetField("Reason")?.GetValue(refusal)?.ToString() ?? "Native admission refused";
            }
            catch (System.Exception error) { Report(error); return "Meta Rules unavailable"; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader;

namespace DivineDynasties.CivilianResponse
{
    public readonly struct RoyalHeirCandidate
    {
        public readonly long ActorId;
        public readonly int Stewardship;
        public readonly int Diplomacy;
        public readonly int Intelligence;
        public readonly int Warfare;
        public readonly int Level;
        public readonly int Age;
        public readonly bool Wise;
        public readonly bool Honest;
        public readonly bool Ambitious;
        public readonly bool Stupid;
        public readonly bool Mad;
        public readonly bool IsCityLeader;
        public readonly bool IsArmyCaptain;

        public RoyalHeirCandidate(
            long actorId, int stewardship, int diplomacy, int intelligence, int warfare,
            int level, int age, bool wise, bool honest, bool ambitious,
            bool stupid, bool mad, bool isCityLeader, bool isArmyCaptain)
        {
            ActorId = actorId;
            Stewardship = stewardship;
            Diplomacy = diplomacy;
            Intelligence = intelligence;
            Warfare = warfare;
            Level = level;
            Age = age;
            Wise = wise;
            Honest = honest;
            Ambitious = ambitious;
            Stupid = stupid;
            Mad = mad;
            IsCityLeader = isCityLeader;
            IsArmyCaptain = isArmyCaptain;
        }
    }

    public readonly struct SoldierCandidate
    {
        public readonly long ActorId;
        public readonly int Warfare;
        public readonly int Level;
        public readonly int Kills;
        public readonly int Age;
        public readonly bool Veteran;
        public readonly bool Strong;
        public readonly bool Tough;
        public readonly bool Wise;
        public readonly bool Coward;

        public SoldierCandidate(
            long actorId, int warfare, int level, int kills, int age,
            bool veteran, bool strong, bool tough, bool wise, bool coward)
        {
            ActorId = actorId;
            Warfare = warfare;
            Level = level;
            Kills = kills;
            Age = age;
            Veteran = veteran;
            Strong = strong;
            Tough = tough;
            Wise = wise;
            Coward = coward;
        }
    }

    public sealed class LeadershipTermRecord
    {
        public long ActorId;
        public string Role;
        public long EntityId;
        public string SelectionMode;
        public double StartTime;
        public double EndTime; // < 0 means active
    }

    // Pure merit ranking for eligible royal bloodline heirs and army captains.
    // Strictly preserves bloodline eligibility (only ranks already-admitted royal
    // clan members) and reuses Diplomacy Overhaul's city Merit policy when present.
    public static class DynasticMerit
    {
        public static int ScoreRoyalHeir(RoyalHeirCandidate c)
        {
            int score = Math.Max(0, c.Stewardship) * 3
                      + Math.Max(0, c.Diplomacy) * 2
                      + Math.Max(0, c.Intelligence) * 2
                      + Math.Max(0, c.Warfare)
                      + Math.Max(0, c.Level) * 2;
            if (c.IsCityLeader) score += 6;
            if (c.IsArmyCaptain) score += 4;
            if (c.Wise) score += 4;
            if (c.Honest) score += 2;
            if (c.Ambitious) score += 2;
            if (c.Stupid) score -= 8;
            if (c.Mad) score -= 12;
            return score;
        }

        public static long PickBestRoyalHeir(IReadOnlyList<RoyalHeirCandidate> eligibleHeirs)
        {
            if (eligibleHeirs == null || eligibleHeirs.Count == 0) return 0;
            long bestId = 0;
            int bestScore = int.MinValue;
            int bestAge = -1;

            for (int i = 0; i < eligibleHeirs.Count; i++)
            {
                var c = eligibleHeirs[i];
                if (c.ActorId <= 0) continue;
                int score = ScoreRoyalHeir(c);
                bool better = bestId == 0
                    || score > bestScore
                    || (score == bestScore && c.Age > bestAge)
                    || (score == bestScore && c.Age == bestAge && c.ActorId < bestId);
                if (better)
                {
                    bestId = c.ActorId;
                    bestScore = score;
                    bestAge = c.Age;
                }
            }
            return bestId;
        }

        public static int ScoreMilitaryCaptain(SoldierCandidate c)
        {
            int score = Math.Max(0, c.Warfare) * 3
                      + Math.Max(0, c.Level) * 4
                      + Math.Min(40, Math.Max(0, c.Kills) * 2);
            if (c.Veteran) score += 8;
            if (c.Strong) score += 4;
            if (c.Tough) score += 3;
            if (c.Wise) score += 4;
            if (c.Coward) score -= 10;
            return score;
        }

        public static long PickBestCaptain(IReadOnlyList<SoldierCandidate> soldiers)
        {
            if (soldiers == null || soldiers.Count == 0) return 0;
            long bestId = 0;
            int bestScore = int.MinValue;
            int bestAge = -1;

            for (int i = 0; i < soldiers.Count; i++)
            {
                var c = soldiers[i];
                if (c.ActorId <= 0) continue;
                int score = ScoreMilitaryCaptain(c);
                bool better = bestId == 0
                    || score > bestScore
                    || (score == bestScore && c.Age > bestAge)
                    || (score == bestScore && c.Age == bestAge && c.ActorId < bestId);
                if (better)
                {
                    bestId = c.ActorId;
                    bestScore = score;
                    bestAge = c.Age;
                }
            }
            return bestId;
        }
    }

    // Read-only authoritative leadership term ledger exposed for Observatory/Companion.
    public static class LeadershipObservation
    {
        private const int Capacity = 256;
        private static readonly List<LeadershipTermRecord> terms = new List<LeadershipTermRecord>(Capacity);
        private static MapStats epoch;

        private static void EnsureEpoch()
        {
            var cur = World.world?.map_stats;
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                terms.Clear();
            }
        }

        internal static void RecordAppointment(long actorId, string role, long entityId, string mode, double now)
        {
            EnsureEpoch();
            if (actorId <= 0 || entityId <= 0 || string.IsNullOrEmpty(role)) return;

            // Close any prior active term for the same role + entity.
            for (int i = terms.Count - 1; i >= 0; i--)
            {
                var t = terms[i];
                if (t.EndTime < 0 && t.Role == role && t.EntityId == entityId)
                {
                    if (t.ActorId == actorId) return; // Same incumbent, no duplicate term.
                    t.EndTime = now;
                    break;
                }
            }

            if (terms.Count >= Capacity) terms.RemoveAt(0);
            terms.Add(new LeadershipTermRecord
            {
                ActorId = actorId,
                Role = role,
                EntityId = entityId,
                SelectionMode = mode ?? "native",
                StartTime = now,
                EndTime = -1.0
            });
        }

        public static List<LeadershipTermRecord> SnapshotForActor(long actorId, int limit = 16)
        {
            EnsureEpoch();
            var result = new List<LeadershipTermRecord>();
            if (actorId <= 0 || limit <= 0) return result;
            for (int i = terms.Count - 1; i >= 0 && result.Count < limit; i--)
                if (terms[i].ActorId == actorId) result.Add(terms[i]);
            return result;
        }

        public static List<LeadershipTermRecord> SnapshotRecent(int limit = 25)
        {
            EnsureEpoch();
            var result = new List<LeadershipTermRecord>();
            if (limit <= 0) return result;
            for (int i = terms.Count - 1; i >= 0 && result.Count < limit; i--)
                result.Add(terms[i]);
            return result;
        }
    }

    internal static class DynasticLeadershipHooks
    {
        private const string DiplomacyUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private static bool enabled;
        private static bool royalMeritOn, captainMeritOn;
        private static bool policyChecked;
        private static Func<Kingdom, string, int> policyValue;
        private static string officeKey;
        private static int meritOption = -1;
        [ThreadStatic] private static string pendingKingMode;
        [ThreadStatic] private static string pendingCaptainMode;

        internal static void Install(Harmony harmony, bool royalMerit, bool captainMerit)
        {
            if (enabled) return;
            enabled = true;
            royalMeritOn = royalMerit;
            captainMeritOn = captainMerit;
            if (royalMeritOn)
                harmony.CreateClassProcessor(typeof(RoyalBloodlineMeritPatch)).Patch();
            if (captainMeritOn)
                harmony.CreateClassProcessor(typeof(MilitaryCaptainMeritPatch)).Patch();
            harmony.CreateClassProcessor(typeof(KingTermObserver)).Patch();
            harmony.CreateClassProcessor(typeof(LeaderTermObserver)).Patch();
            harmony.CreateClassProcessor(typeof(CaptainTermObserver)).Patch();
        }

        private static bool UsesMeritCrown(Kingdom kingdom)
        {
            if (kingdom == null || !kingdom.isAlive()) return false;
            if (!policyChecked)
            {
                policyChecked = true;
                try
                {
                    foreach (var mod in WorldBoxMod.LoadedMods)
                    {
                        var decl = mod?.GetDeclaration();
                        if (decl == null || !string.Equals(decl.UID, DiplomacyUid, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var pol = mod.GetType().Assembly.GetType("DiplomacyOverhaul.Policies", false, false);
                        if (pol == null) continue;
                        var val = pol.GetMethod("Value", BindingFlags.Public | BindingFlags.Static, null,
                            new[] { typeof(Kingdom), typeof(string) }, null);
                        var officeField = pol.GetField("Office", BindingFlags.Public | BindingFlags.Static);
                        var meritField = pol.GetField("Merit", BindingFlags.Public | BindingFlags.Static);
                        if (val?.ReturnType == typeof(int) && officeField != null && meritField != null)
                        {
                            policyValue = (Func<Kingdom, string, int>)Delegate.CreateDelegate(
                                typeof(Func<Kingdom, string, int>), val, false);
                            officeKey = officeField.GetValue(null) as string;
                            meritOption = Convert.ToInt32(meritField.GetValue(null));
                        }
                        break;
                    }
                }
                catch (Exception) { }
            }
            // If Diplomacy Overhaul is installed, apply royal bloodline merit whenever the
            // kingdom is NOT explicitly Hereditary-only (or specifically chose Merit),
            // preserving founding royal-clan rights in all cases.
            if (policyValue != null && !string.IsNullOrEmpty(officeKey) && meritOption >= 0)
            {
                try { return policyValue(kingdom, officeKey) == meritOption; }
                catch (Exception) { }
            }
            return true;
        }

        [HarmonyPatch(typeof(SuccessionTool), "getKingFromRoyalClan", new[] { typeof(Kingdom), typeof(Actor) })]
        private static class RoyalBloodlineMeritPatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
            {
                if (!royalMeritOn || pKingdom == null || !pKingdom.isAlive() || pKingdom.data == null)
                    return true;
                if (!UsesMeritCrown(pKingdom))
                    return true;
                long royalClanId = pKingdom.data.royal_clan_id;
                if (!royalClanId.hasValue()) return true;
                var clan = World.world?.clans?.get(royalClanId);
                if (clan == null || clan.isRekt() || clan.units == null || clan.units.Count <= 1)
                    return true;

                var candidates = new List<RoyalHeirCandidate>();
                var byId = new Dictionary<long, Actor>();
                foreach (var unit in clan.units)
                {
                    if (unit == null || ReferenceEquals(unit, pExcludeActor) || !unit.isAlive()) continue;
                    if (!clan.fitToRule(unit, pKingdom)) continue;
                    long id = unit.getID();
                    if (id <= 0 || byId.ContainsKey(id)) continue;
                    byId[id] = unit;
                    candidates.Add(new RoyalHeirCandidate(
                        id, unit.stewardship, unit.diplomacy, unit.intelligence, unit.warfare,
                        unit.level, unit.getAge(),
                        unit.hasTrait("wise") || unit.hasTrait("genius"),
                        unit.hasTrait("honest"),
                        unit.hasTrait("ambitious"),
                        unit.hasTrait("stupid"),
                        unit.hasTrait("madness"),
                        unit.isCityLeader(),
                        unit.is_army_captain));
                }
                if (candidates.Count == 0) return true;
                long winnerId = DynasticMerit.PickBestRoyalHeir(candidates);
                if (winnerId > 0 && byId.TryGetValue(winnerId, out var winner))
                {
                    pendingKingMode = "bloodline_merit";
                    __result = winner;
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Army), "findCaptain")]
        private static class MilitaryCaptainMeritPatch
        {
            [HarmonyPriority(Priority.Normal)]
            private static bool Prefix(Army __instance)
            {
                if (!captainMeritOn || __instance == null || __instance.isLocked() || __instance.units == null)
                    return true;
                if (__instance.hasCaptain() && __instance.getCaptain().isKingdomCiv())
                    return true;
                if (__instance.units.Count == 0) return true;

                var candidates = new List<SoldierCandidate>();
                var byId = new Dictionary<long, Actor>();
                foreach (var u in __instance.units)
                {
                    if (u == null || !u.isAlive() || !u.isKingdomCiv() || u.isKing() || u.isCityLeader())
                        continue;
                    long id = u.getID();
                    if (id <= 0 || byId.ContainsKey(id)) continue;
                    byId[id] = u;
                    candidates.Add(new SoldierCandidate(
                        id, u.warfare, u.level, u.data != null ? u.data.kills : 0, u.getAge(),
                        u.hasTrait("veteran"),
                        u.hasTrait("strong") || u.hasTrait("giant"),
                        u.hasTrait("tough"),
                        u.hasTrait("wise") || u.hasTrait("genius"),
                        u.hasTrait("weak") || u.hasTrait("pacifist")));
                }
                if (candidates.Count == 0) return true;
                long bestId = DynasticMerit.PickBestCaptain(candidates);
                if (bestId > 0 && byId.TryGetValue(bestId, out var best))
                {
                    pendingCaptainMode = "military_merit";
                    __instance.setCaptain(best, false);
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Kingdom), "setKing", new[] { typeof(Actor), typeof(bool) })]
        private static class KingTermObserver
        {
            private static void Postfix(Kingdom __instance, Actor pActor, bool pFromLoad)
            {
                if (pFromLoad || __instance == null || pActor == null || !pActor.isAlive() || World.world == null)
                    return;
                string mode = pendingKingMode ?? "native";
                pendingKingMode = null;
                LeadershipObservation.RecordAppointment(pActor.getID(), "king", __instance.getID(), mode,
                    World.world.getCurWorldTime());
            }
        }

        [HarmonyPatch(typeof(City), "setLeader", new[] { typeof(Actor), typeof(bool) })]
        private static class LeaderTermObserver
        {
            private static void Postfix(City __instance, Actor pActor, bool pNew)
            {
                if (!pNew || __instance == null || pActor == null || !pActor.isAlive() || World.world == null)
                    return;
                LeadershipObservation.RecordAppointment(pActor.getID(), "city_leader", __instance.getID(), "native",
                    World.world.getCurWorldTime());
            }
        }

        [HarmonyPatch(typeof(Army), "setCaptain", new[] { typeof(Actor), typeof(bool) })]
        private static class CaptainTermObserver
        {
            private static void Postfix(Army __instance, Actor pActor, bool pFromLoad)
            {
                if (pFromLoad || __instance == null || pActor == null || !pActor.isAlive() || World.world == null)
                    return;
                string mode = pendingCaptainMode ?? "native";
                pendingCaptainMode = null;
                LeadershipObservation.RecordAppointment(pActor.getID(), "army_captain", __instance.getID(), mode,
                    World.world.getCurWorldTime());
            }
        }
    }
}

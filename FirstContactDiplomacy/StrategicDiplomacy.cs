using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DivineDynasties.FirstContact
{
    // Pure deterministic geopolitical rules: balance of power, strategic alliance
    // affinity against shared threats, war exhaustion, diplomatic reputation, and
    // post-conquest occupation unrest.
    public static class GeopoliticsRules
    {
        public const int MinHegemonWarriors = 30;
        public const int MaxExhaustion = 100;
        public const int MaxOccupationYears = 10;
        public const int ReparationsReserveFloor = 50;
        public const int MaxWarIndemnity = 250;
        public const int MaxAnnualTribute = 30;
        public const int DefaultTributeYears = 5;

        public static int ComputeWarIndemnity(
            int loserCapitalGold, int warAgeYears, int totalDeaths, bool decisiveWinner)
        {
            if (!decisiveWinner || loserCapitalGold <= ReparationsReserveFloor) return 0;
            int surplus = loserCapitalGold - ReparationsReserveFloor;
            int pct = 15 + Math.Min(10, Math.Max(0, warAgeYears) + (Math.Max(0, totalDeaths) / 25));
            int raw = (int)((long)surplus * pct / 100L);
            return Math.Max(0, Math.Min(MaxWarIndemnity, Math.Min(surplus, raw)));
        }

        public static int ComputeTruceYears(int warAgeYears, int totalDeaths, bool decisiveWinner)
        {
            int years = 5 + Math.Min(4, Math.Max(0, warAgeYears) / 2) + Math.Min(3, Math.Max(0, totalDeaths) / 30);
            if (!decisiveWinner) years = Math.Min(years, 8);
            return Math.Max(5, Math.Min(12, years));
        }

        public static int ComputeAnnualTribute(int victorWarriors, int loserWarriors, bool decisiveWinner)
        {
            if (!decisiveWinner) return 0;
            int v = Math.Max(0, victorWarriors);
            int l = Math.Max(0, loserWarriors);
            if (v < 15 || v < l * 2) return 0;
            int gap = v - l;
            return Math.Max(10, Math.Min(MaxAnnualTribute, 10 + (gap / 5)));
        }

        public static int TreatyOpinionDelta(
            int truceYearsRemaining, bool isTributePayee, bool isTributePayer, int truceBrokenCount)
        {
            int delta = 0;
            if (truceYearsRemaining > 0) delta += 12;
            if (isTributePayer) delta -= 6;
            else if (isTributePayee) delta += 4;
            if (truceBrokenCount > 0) delta -= Math.Min(40, truceBrokenCount * 20);
            return Math.Max(-40, Math.Min(20, delta));
        }

        public static int BalanceOfPowerOpinion(
            int myWarriors, int theirWarriors, int sharedThreatWarriors,
            bool alreadyAllied, bool areEnemies)
        {
            if (areEnemies) return 0;
            int my = Math.Max(1, myWarriors);
            int theirs = Math.Max(0, theirWarriors);
            int delta = 0;

            // Threatening hegemon: a much stronger non-allied power alarms smaller realms.
            if (!alreadyAllied && theirs >= MinHegemonWarriors && theirs >= my * 2)
            {
                int ratio = Math.Min(5, theirs / my);
                delta -= 10 + (ratio - 2) * 5; // -10 to -25
            }

            // Shared existential threat encourages strategic coalition building.
            if (sharedThreatWarriors >= MinHegemonWarriors && sharedThreatWarriors > my + theirs / 2)
            {
                delta += alreadyAllied ? 10 : 20;
            }

            return Math.Max(-30, Math.Min(25, delta));
        }

        public static int WarExhaustionLevel(int activeWarYears, int warCasualties, int livingWarriors)
        {
            if (activeWarYears <= 0 && warCasualties <= 0) return 0;
            int duration = Math.Max(0, activeWarYears) * 6;
            int denom = Math.Max(1, warCasualties + Math.Max(0, livingWarriors));
            int lossScore = (int)((long)Math.Max(0, warCasualties) * 60L / denom);
            return Math.Max(0, Math.Min(MaxExhaustion, duration + lossScore));
        }

        public static int WarExhaustionLoyaltyDelta(int exhaustion)
        {
            if (exhaustion < 40) return 0;
            int penalty = (exhaustion - 30) / 4; // 40->-2, 60->-7, 90->-15
            return -Math.Max(1, Math.Min(15, penalty));
        }

        // Direct reduction applied to DiplomacyOverhaul.PeaceTalks.Expectation
        // under protracted war exhaustion so bloody stalemates reach peace faster.
        public static float ExhaustionPeaceExpectationReduction(int exhaustion)
        {
            if (exhaustion < 35) return 0f;
            float scaled = (exhaustion - 35) * 0.4f;
            return Math.Min(25f, scaled);
        }

        public static int DiplomaticReputationPenalty(int recentAggressiveWars, int recentConquests)
        {
            int score = Math.Max(0, recentAggressiveWars) * 8 + Math.Max(0, recentConquests) * 5;
            return -Math.Min(30, score);
        }

        public static int OccupationUnrestDelta(int yearsSinceCapture, bool sameCulture, bool sameReligion)
        {
            if (yearsSinceCapture < 0 || yearsSinceCapture >= MaxOccupationYears) return 0;
            int basePenalty = 20 - (yearsSinceCapture * 2);
            if (sameCulture) basePenalty -= 5;
            if (sameReligion) basePenalty -= 4;
            return basePenalty > 0 ? -basePenalty : 0;
        }
    }

    // Read-only diplomatic standing contract exposed for Companion/Observatory.
    public static class DiplomacyStandingObservation
    {
        public static bool TryReadKingdomStanding(
            Kingdom kingdom, out int warExhaustion, out int reputationPenalty, out int occupiedCityCount)
        {
            warExhaustion = reputationPenalty = occupiedCityCount = 0;
            if (kingdom == null || !StrategicDiplomacyHooks.Installed || World.world == null)
                return false;
            return StrategicDiplomacyHooks.SnapshotKingdom(
                kingdom, out warExhaustion, out reputationPenalty, out occupiedCityCount);
        }

        public static bool TryReadTreatyTotals(
            out int treatiesSigned, out int activeTreaties, out int reparationsPaid,
            out int tributesPaid, out int trucesBroken)
        {
            treatiesSigned = activeTreaties = reparationsPaid = tributesPaid = trucesBroken = 0;
            if (!StrategicDiplomacyHooks.Installed || World.world == null)
                return false;
            return StrategicDiplomacyHooks.SnapshotTreaties(
                out treatiesSigned, out activeTreaties, out reparationsPaid,
                out tributesPaid, out trucesBroken);
        }
    }

    internal static class StrategicDiplomacyHooks
    {
        private const string OpinionBalance = "dd_balance_of_power";
        private const string OpinionReputation = "dd_diplomatic_reputation";
        private const string OpinionTreaty = "dd_peace_treaty";
        private const string LoyaltyExhaustion = "dd_war_exhaustion";
        private const string LoyaltyOccupation = "dd_occupation_unrest";
        private const int MaxTrackedEntities = 512;
        private const double TributeInterval = 60.0;

        internal static bool Installed { get; private set; }
        internal static bool PeaceTalksBound { get; private set; }
        private const string DiplomacyUid = "LAPIS0X0_DIPLOMACY_OVERHAUL";
        private static AccessTools.FieldRef<City, Kingdom> cityKingdomRef;
        private static AccessTools.FieldRef<MapBox, MapStats> worldStatsRef;

        private sealed class AggressionRecord
        {
            internal int AggressiveWars;
            internal int Conquests;
            internal int TruceBreaks;
            internal double LastAggressionTime;
        }

        private sealed class TreatyRecord
        {
            internal long RealmA;
            internal long RealmB;
            internal long VictorId;
            internal long PayerId;
            internal double SignedAt;
            internal int TruceYears;
            internal int TributePerYear;
            internal int TributeYearsRemaining;
            internal double LastTributeTime;
        }

        private static readonly Dictionary<long, AggressionRecord> aggressionByKingdom = new Dictionary<long, AggressionRecord>();
        private static readonly Dictionary<long, double> capturedYearByCity = new Dictionary<long, double>();
        private static readonly Dictionary<string, TreatyRecord> treatiesByPair = new Dictionary<string, TreatyRecord>(StringComparer.Ordinal);
        private static int treatiesSignedCount, reparationsGoldTotal, tributesGoldTotal, trucesBrokenCount;
        private static double lastTributeSweep;
        private static MapStats epoch;

        internal static void Install(Harmony harmony)
        {
            if (Installed) return;
            cityKingdomRef = AccessTools.FieldRefAccess<City, Kingdom>("kingdom");
            worldStatsRef = AccessTools.FieldRefAccess<MapBox, MapStats>("map_stats");
            if (cityKingdomRef == null || worldStatsRef == null) return;

            RegisterAssets();
            var newWar = AccessTools.DeclaredMethod(typeof(WarManager), "newWar",
                new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset) });
            var endWar = AccessTools.DeclaredMethod(typeof(WarManager), "endWar",
                new[] { typeof(War), typeof(WarWinner) });
            var updateWars = AccessTools.DeclaredMethod(typeof(WarManager), "update",
                new[] { typeof(float) });
            var joinKingdom = AccessTools.DeclaredMethod(typeof(City), "joinAnotherKingdom",
                new[] { typeof(Kingdom), typeof(bool), typeof(bool) });
            if (newWar != null)
                harmony.Patch(newWar, postfix: new HarmonyMethod(typeof(StrategicDiplomacyHooks), nameof(AfterNewWar)));
            if (endWar != null)
                harmony.Patch(endWar, postfix: new HarmonyMethod(typeof(StrategicDiplomacyHooks), nameof(AfterEndWar)));
            if (updateWars != null)
                harmony.Patch(updateWars, postfix: new HarmonyMethod(typeof(StrategicDiplomacyHooks), nameof(AfterWarManagerUpdate)));
            if (joinKingdom != null)
                harmony.Patch(joinKingdom, postfix: new HarmonyMethod(typeof(StrategicDiplomacyHooks), nameof(AfterCityTransfer)));
            TryBindPeaceTalksExpectation(harmony);
            Installed = true;
        }

        // Optional direct bridge to DiplomacyOverhaul.PeaceTalks.Expectation(War, Kingdom).
        // Zero hard reference: compiles strictly with -OriginalAssembly and stays no-op if absent.
        private static void TryBindPeaceTalksExpectation(Harmony harmony)
        {
            try
            {
                foreach (var mod in NeoModLoader.WorldBoxMod.LoadedMods)
                {
                    var decl = mod?.GetDeclaration();
                    if (decl == null || !string.Equals(decl.UID, DiplomacyUid, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var peaceType = mod.GetType().Assembly.GetType("DiplomacyOverhaul.PeaceTalks", false, false);
                    var expectation = peaceType?.GetMethod("Expectation",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                        null, new[] { typeof(War), typeof(Kingdom) }, null);
                    if (expectation != null && expectation.ReturnType == typeof(float))
                    {
                        harmony.Patch(expectation,
                            postfix: new HarmonyMethod(typeof(StrategicDiplomacyHooks), nameof(AfterPeaceExpectation)));
                        PeaceTalksBound = true;
                    }
                    break;
                }
            }
            catch (Exception) { }
        }

        private static void AfterPeaceExpectation(War pWar, Kingdom pLeader, ref float __result)
        {
            if (!Installed || pWar == null || pLeader == null || !pLeader.isAlive() || __result <= 0f)
                return;
            try
            {
                int ex = ExhaustionFor(pLeader);
                float reduction = GeopoliticsRules.ExhaustionPeaceExpectationReduction(ex);
                if (reduction > 0f)
                    __result = Math.Max(0f, __result - reduction);
            }
            catch (Exception) { }
        }

        private static void RegisterAssets()
        {
            RegisterLocale("dd_opinion_balance_of_power", "Balance of power");
            RegisterLocale("dd_opinion_reputation", "Aggressive expansion");
            RegisterLocale("dd_opinion_peace_treaty", "Peace treaty");
            RegisterLocale("dd_loyalty_war_exhaustion", "War exhaustion");
            RegisterLocale("dd_loyalty_occupation_unrest", "Recent conquest unrest");

            var opinions = AssetManager.opinion_library;
            if (opinions != null)
            {
                if (!opinions.has(OpinionBalance))
                {
                    opinions.add(new OpinionAsset
                    {
                        id = OpinionBalance,
                        translation_key = "dd_opinion_balance_of_power",
                        calc = CalculateBalanceOpinion
                    });
                }
                if (!opinions.has(OpinionReputation))
                {
                    opinions.add(new OpinionAsset
                    {
                        id = OpinionReputation,
                        translation_key = "dd_opinion_reputation",
                        calc = CalculateReputationOpinion
                    });
                }
                if (!opinions.has(OpinionTreaty))
                {
                    opinions.add(new OpinionAsset
                    {
                        id = OpinionTreaty,
                        translation_key = "dd_opinion_peace_treaty",
                        calc = CalculateTreatyOpinion
                    });
                }
            }

            var loyalties = AssetManager.loyalty_library;
            if (loyalties != null)
            {
                if (!loyalties.has(LoyaltyExhaustion))
                {
                    loyalties.add(new LoyaltyAsset
                    {
                        id = LoyaltyExhaustion,
                        translation_key = "dd_loyalty_war_exhaustion",
                        translation_key_negative = "dd_loyalty_war_exhaustion",
                        calc = CalculateExhaustionLoyalty
                    });
                }
                if (!loyalties.has(LoyaltyOccupation))
                {
                    loyalties.add(new LoyaltyAsset
                    {
                        id = LoyaltyOccupation,
                        translation_key = "dd_loyalty_occupation_unrest",
                        translation_key_negative = "dd_loyalty_occupation_unrest",
                        calc = CalculateOccupationLoyalty
                    });
                }
            }
        }

        private static void RegisterLocale(string key, string value)
        {
            NeoModLoader.General.LM.Add("en", key, value);
            if (LocalizedTextManager.instance != null)
                NeoModLoader.General.LM.AddToCurrentLocale(key, value);
        }

        private static void EnsureEpoch()
        {
            var world = World.world;
            var cur = world == null ? null : worldStatsRef(world);
            if (!ReferenceEquals(cur, epoch))
            {
                epoch = cur;
                aggressionByKingdom.Clear();
                capturedYearByCity.Clear();
                treatiesByPair.Clear();
                treatiesSignedCount = reparationsGoldTotal = tributesGoldTotal = trucesBrokenCount = 0;
                lastTributeSweep = 0.0;
            }
        }

        private static string PairKey(long a, long b)
        {
            return a <= b ? (a + ":" + b) : (b + ":" + a);
        }

        private static int TransferCapitalGold(Kingdom payer, Kingdom recipient, int requested)
        {
            if (requested <= 0 || payer == null || recipient == null || !payer.isAlive() || !recipient.isAlive())
                return 0;
            var fromCap = payer.capital;
            var toCap = recipient.capital;
            if (fromCap == null || toCap == null || !fromCap.isAlive() || !toCap.isAlive() || ReferenceEquals(fromCap, toCap))
                return 0;
            int available = fromCap.getResourcesAmount("gold");
            int transferable = Math.Min(requested, Math.Max(0, available - GeopoliticsRules.ReparationsReserveFloor));
            if (transferable <= 0) return 0;
            // Conservation guarantee: measure exact gold delta stored in recipient's stockpile.
            int beforeTo = toCap.getResourcesAmount("gold");
            toCap.addResourcesToRandomStockpile("gold", transferable);
            int stored = Math.Max(0, toCap.getResourcesAmount("gold") - beforeTo);
            if (stored > 0)
                fromCap.takeResource("gold", stored);
            return stored;
        }

        private static void AfterNewWar(Kingdom pAttacker, Kingdom pDefender, War __result)
        {
            if (!Installed || __result == null || pAttacker == null || !pAttacker.isAlive() || !pAttacker.isCiv())
                return;
            EnsureEpoch();
            long id = pAttacker.getID();
            if (id <= 0) return;
            if (!aggressionByKingdom.TryGetValue(id, out var rec))
            {
                if (aggressionByKingdom.Count >= MaxTrackedEntities) aggressionByKingdom.Clear();
                rec = new AggressionRecord();
                aggressionByKingdom[id] = rec;
            }
            rec.AggressiveWars = Math.Min(6, rec.AggressiveWars + 1);
            rec.LastAggressionTime = World.world.getCurWorldTime();

            if (pDefender != null && pDefender.isAlive() && pDefender.isCiv())
            {
                string pair = PairKey(id, pDefender.getID());
                if (treatiesByPair.TryGetValue(pair, out var treaty))
                {
                    int elapsed = Math.Max(0, Date.getYearsSince(treaty.SignedAt));
                    if (elapsed < treaty.TruceYears)
                    {
                        rec.TruceBreaks = Math.Min(4, rec.TruceBreaks + 1);
                        trucesBrokenCount++;
                    }
                    treatiesByPair.Remove(pair);
                }
            }
        }

        private static void AfterEndWar(War pWar, WarWinner pWinner)
        {
            if (!Installed || pWar == null || World.world == null) return;
            if (pWinner == WarWinner.Merged || pWinner == WarWinner.Nobody) return;
            try
            {
                EnsureEpoch();
                var attacker = pWar.getMainAttacker();
                var defender = pWar.getMainDefender();
                if (attacker == null || defender == null || ReferenceEquals(attacker, defender) ||
                    !attacker.isAlive() || !defender.isAlive() || !attacker.isCiv() || !defender.isCiv())
                    return;

                bool decisive = pWinner == WarWinner.Attackers || pWinner == WarWinner.Defenders;
                var victor = pWinner == WarWinner.Attackers ? attacker : (pWinner == WarWinner.Defenders ? defender : null);
                var loser = pWinner == WarWinner.Attackers ? defender : (pWinner == WarWinner.Defenders ? attacker : null);

                int age = pWar.getAge();
                int deaths = pWar.getDeadAttackers() + pWar.getDeadDefenders();
                int truceYears = GeopoliticsRules.ComputeTruceYears(age, deaths, decisive);
                int indemnityPaid = 0;
                int annualTribute = 0;

                if (decisive && victor != null && loser != null)
                {
                    int loserGold = loser.capital != null && loser.capital.isAlive()
                        ? loser.capital.getResourcesAmount("gold") : 0;
                    int indemnity = GeopoliticsRules.ComputeWarIndemnity(loserGold, age, deaths, true);
                    indemnityPaid = TransferCapitalGold(loser, victor, indemnity);
                    reparationsGoldTotal += indemnityPaid;
                    annualTribute = GeopoliticsRules.ComputeAnnualTribute(
                        victor.countTotalWarriors(), loser.countTotalWarriors(), true);
                }

                string pair = PairKey(attacker.getID(), defender.getID());
                if (treatiesByPair.Count >= MaxTrackedEntities) treatiesByPair.Clear();
                double now = World.world.getCurWorldTime();
                treatiesByPair[pair] = new TreatyRecord
                {
                    RealmA = Math.Min(attacker.getID(), defender.getID()),
                    RealmB = Math.Max(attacker.getID(), defender.getID()),
                    VictorId = victor != null ? victor.getID() : 0L,
                    PayerId = loser != null ? loser.getID() : 0L,
                    SignedAt = now,
                    TruceYears = truceYears,
                    TributePerYear = annualTribute,
                    TributeYearsRemaining = annualTribute > 0 ? GeopoliticsRules.DefaultTributeYears : 0,
                    LastTributeTime = now
                };
                treatiesSignedCount++;
            }
            catch (Exception) { }
        }

        private static void AfterWarManagerUpdate()
        {
            if (!Installed || World.world == null || treatiesByPair.Count == 0) return;
            try
            {
                EnsureEpoch();
                double now = World.world.getCurWorldTime();
                if (now - lastTributeSweep < TributeInterval && now >= lastTributeSweep)
                    return;
                lastTributeSweep = now;
                var expired = new List<string>();
                foreach (var kv in treatiesByPair)
                {
                    var t = kv.Value;
                    int elapsed = Math.Max(0, Date.getYearsSince(t.SignedAt));
                    if (elapsed >= t.TruceYears && t.TributeYearsRemaining <= 0)
                    {
                        expired.Add(kv.Key);
                        continue;
                    }
                    if (t.TributeYearsRemaining > 0 && t.TributePerYear > 0 &&
                        Date.getYearsSince(t.LastTributeTime) >= 1)
                    {
                        var payer = World.world.kingdoms.get(t.PayerId);
                        var victor = World.world.kingdoms.get(t.VictorId);
                        if (payer == null || victor == null || !payer.isAlive() || !victor.isAlive() || payer.isEnemy(victor))
                        {
                            t.TributeYearsRemaining = 0;
                            continue;
                        }
                        int paid = TransferCapitalGold(payer, victor, t.TributePerYear);
                        tributesGoldTotal += paid;
                        t.TributeYearsRemaining--;
                        t.LastTributeTime = now;
                    }
                }
                for (int i = 0; i < expired.Count; i++) treatiesByPair.Remove(expired[i]);
            }
            catch (Exception) { }
        }

        private static void AfterCityTransfer(City __instance, Kingdom pNewSetKingdom, bool pCaptured, bool pRebellion)
        {
            if (!Installed || __instance == null || !pCaptured || pRebellion || pNewSetKingdom == null)
                return;
            EnsureEpoch();
            long cityId = __instance.getID();
            double now = World.world.getCurWorldTime();
            if (cityId > 0)
            {
                if (capturedYearByCity.Count >= MaxTrackedEntities) capturedYearByCity.Clear();
                capturedYearByCity[cityId] = now;
            }
            long kingdomId = pNewSetKingdom.getID();
            if (kingdomId > 0)
            {
                if (!aggressionByKingdom.TryGetValue(kingdomId, out var rec))
                {
                    if (aggressionByKingdom.Count >= MaxTrackedEntities) aggressionByKingdom.Clear();
                    rec = new AggressionRecord();
                    aggressionByKingdom[kingdomId] = rec;
                }
                rec.Conquests = Math.Min(8, rec.Conquests + 1);
                rec.LastAggressionTime = now;
            }
        }

        private static int CalculateBalanceOpinion(Kingdom pMain, Kingdom pTarget)
        {
            if (!Installed || pMain == null || pTarget == null || ReferenceEquals(pMain, pTarget) ||
                !pMain.isAlive() || !pTarget.isAlive() || !pMain.isCiv() || !pTarget.isCiv())
                return 0;
            if (!Main.Knows(pMain, pTarget)) return 0;

            bool allied = pMain.hasAlliance() && pTarget.hasAlliance() &&
                ReferenceEquals(pMain.getAlliance(), pTarget.getAlliance());
            bool enemies = pMain.isEnemy(pTarget);
            int myWarriors = pMain.countTotalWarriors();
            int theirWarriors = pTarget.countTotalWarriors();

            int sharedThreat = 0;
            var kingdoms = World.world?.kingdoms;
            if (kingdoms != null)
            {
                foreach (var k in kingdoms)
                {
                    if (k == null || !k.isAlive() || !k.isCiv() || ReferenceEquals(k, pMain) || ReferenceEquals(k, pTarget))
                        continue;
                    if (!pMain.isEnemy(k) || !pTarget.isEnemy(k)) continue;
                    int w = k.countTotalWarriors();
                    if (w > sharedThreat) sharedThreat = w;
                }
            }

            return GeopoliticsRules.BalanceOfPowerOpinion(myWarriors, theirWarriors, sharedThreat, allied, enemies);
        }

        private static int CalculateTreatyOpinion(Kingdom pMain, Kingdom pTarget)
        {
            if (!Installed || pMain == null || pTarget == null || ReferenceEquals(pMain, pTarget) ||
                !pMain.isAlive() || !pTarget.isAlive() || !pMain.isCiv() || !pTarget.isCiv())
                return 0;
            if (!Main.Knows(pMain, pTarget)) return 0;
            EnsureEpoch();
            int truceLeft = 0;
            bool payee = false, payer = false;
            if (treatiesByPair.TryGetValue(PairKey(pMain.getID(), pTarget.getID()), out var t))
            {
                int elapsed = Math.Max(0, Date.getYearsSince(t.SignedAt));
                truceLeft = Math.Max(0, t.TruceYears - elapsed);
                if (t.TributeYearsRemaining > 0)
                {
                    payee = t.VictorId == pMain.getID();
                    payer = t.PayerId == pMain.getID();
                }
            }
            int broken = 0;
            if (aggressionByKingdom.TryGetValue(pTarget.getID(), out var rec))
                broken = rec.TruceBreaks;
            return GeopoliticsRules.TreatyOpinionDelta(truceLeft, payee, payer, broken);
        }

        private static int CalculateReputationOpinion(Kingdom pMain, Kingdom pTarget)
        {
            if (!Installed || pMain == null || pTarget == null || ReferenceEquals(pMain, pTarget) ||
                !pMain.isAlive() || !pTarget.isAlive() || !pMain.isCiv() || !pTarget.isCiv())
                return 0;
            if (!Main.Knows(pMain, pTarget)) return 0;
            if (pMain.hasAlliance() && pTarget.hasAlliance() &&
                ReferenceEquals(pMain.getAlliance(), pTarget.getAlliance()))
                return 0;
            return ReputationPenaltyFor(pTarget);
        }

        private static int ReputationPenaltyFor(Kingdom target)
        {
            EnsureEpoch();
            if (target == null || !aggressionByKingdom.TryGetValue(target.getID(), out var rec))
                return 0;
            int yearsQuiet = Math.Max(0, Date.getYearsSince(rec.LastAggressionTime));
            int decayedWars = Math.Max(0, rec.AggressiveWars - (yearsQuiet / 8));
            int decayedConquests = Math.Max(0, rec.Conquests - (yearsQuiet / 6));
            return GeopoliticsRules.DiplomaticReputationPenalty(decayedWars, decayedConquests);
        }

        private static int ExhaustionFor(Kingdom kingdom)
        {
            if (kingdom == null || !kingdom.isAlive() || !kingdom.isCiv()) return 0;
            int worst = 0;
            foreach (var war in kingdom.getWars(false))
            {
                if (war == null || war.hasEnded()) continue;
                bool atk = war.isAttacker(kingdom);
                int dead = atk ? war.getDeadAttackers() : war.getDeadDefenders();
                int alive = atk ? war.countAttackersWarriors() : war.countDefendersWarriors();
                int ex = GeopoliticsRules.WarExhaustionLevel(war.getAge(), dead, alive);
                if (ex > worst) worst = ex;
            }
            return worst;
        }

        private static int CalculateExhaustionLoyalty(City pCity)
        {
            if (!Installed || pCity == null || !pCity.isAlive()) return 0;
            var kingdom = cityKingdomRef(pCity);
            if (kingdom == null || !kingdom.isAlive() || !kingdom.isCiv()) return 0;
            return GeopoliticsRules.WarExhaustionLoyaltyDelta(ExhaustionFor(kingdom));
        }

        private static int CalculateOccupationLoyalty(City pCity)
        {
            if (!Installed || pCity == null || !pCity.isAlive()) return 0;
            EnsureEpoch();
            if (!capturedYearByCity.TryGetValue(pCity.getID(), out double capturedAt))
                return 0;
            int years = Math.Max(0, Date.getYearsSince(capturedAt));
            if (years >= GeopoliticsRules.MaxOccupationYears)
            {
                capturedYearByCity.Remove(pCity.getID());
                return 0;
            }
            var kingdom = cityKingdomRef(pCity);
            bool sameCulture = kingdom != null && pCity.getCulture() != null &&
                ReferenceEquals(pCity.getCulture(), kingdom.getCulture());
            bool sameReligion = kingdom != null && pCity.getReligion() != null &&
                ReferenceEquals(pCity.getReligion(), kingdom.getReligion());
            return GeopoliticsRules.OccupationUnrestDelta(years, sameCulture, sameReligion);
        }

        internal static bool SnapshotKingdom(
            Kingdom kingdom, out int exhaustion, out int reputationPenalty, out int occupiedCities)
        {
            EnsureEpoch();
            exhaustion = ExhaustionFor(kingdom);
            reputationPenalty = ReputationPenaltyFor(kingdom);
            occupiedCities = 0;
            var cities = World.world?.cities;
            if (cities != null)
            {
                foreach (var c in cities)
                {
                    if (c == null || !c.isAlive()) continue;
                    if (!ReferenceEquals(cityKingdomRef(c), kingdom)) continue;
                    if (capturedYearByCity.TryGetValue(c.getID(), out double t) &&
                        Date.getYearsSince(t) < GeopoliticsRules.MaxOccupationYears)
                        occupiedCities++;
                }
            }
            return true;
        }

        internal static bool SnapshotTreaties(
            out int treatiesSigned, out int activeTreaties, out int reparationsPaid,
            out int tributesPaid, out int trucesBroken)
        {
            EnsureEpoch();
            treatiesSigned = treatiesSignedCount;
            activeTreaties = treatiesByPair.Count;
            reparationsPaid = reparationsGoldTotal;
            tributesPaid = tributesGoldTotal;
            trucesBroken = trucesBrokenCount;
            return true;
        }
    }
}

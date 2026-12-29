using System;

namespace DivineDynasties.CivicPayroll
{
    public enum RulerEconomicStance
    {
        Generous = -1,
        Balanced = 0,
        Extractive = 1
    }

    public enum ReliefFundingSource
    {
        None = 0,
        Municipal = 1,
        Royal = 2
    }

    // Pure deterministic market, relief, corruption-safeguard, and living-standard
    // calculations. No Unity/WorldBox runtime dependency so every branch can be
    // verified offline before any native launch.
    public static class MarketPricing
    {
        public const int MinFoodPrice = 1;
        public const int MaxFoodPrice = 10;
        public const int MinEquipmentPrice = 2;
        public const int MaxEquipmentPrice = 120;
        public const int MaxLoyaltyBonus = 12;
        public const int MinLoyaltyPenalty = -20;
        public const int CraftCommissionBaseCost = 10;

        public static RulerEconomicStance ClassifyRulerStance(
            bool greedy, bool evil, bool psychopath,
            bool honest, bool peaceful, bool content, bool ambitious)
        {
            int score = 0;
            if (greedy) score += 2;
            if (evil) score += 1;
            if (psychopath) score += 1;
            if (ambitious) score += 1;
            if (honest) score -= 2;
            if (peaceful) score -= 1;
            if (content) score -= 1;
            if (score >= 2) return RulerEconomicStance.Extractive;
            if (score <= -1) return RulerEconomicStance.Generous;
            return RulerEconomicStance.Balanced;
        }

        public static int FoodPrice(
            int baseCost, int foodTotal, int population,
            float tradeProsperity, RulerEconomicStance stance)
        {
            int anchor = Math.Max(MinFoodPrice, Math.Min(MaxFoodPrice, baseCost <= 0 ? 1 : baseCost));
            int pop = Math.Max(1, population);
            int food = Math.Max(0, foodTotal);
            int perCapitaX10 = (int)Math.Min(1000L, (long)food * 10L / pop);

            int adjusted = anchor;
            if (perCapitaX10 < 10)
                adjusted = Math.Max(anchor + 1, anchor * 2);
            else if (perCapitaX10 < 20)
                adjusted = anchor + 1;
            else if (perCapitaX10 >= 60 && anchor > 1)
                adjusted = Math.Max(MinFoodPrice, (anchor * 7) / 10);

            if (tradeProsperity >= 0f)
            {
                if (tradeProsperity >= 75f && adjusted > anchor) adjusted--;
                else if (tradeProsperity <= 25f && perCapitaX10 < 25) adjusted++;
            }

            if (stance == RulerEconomicStance.Generous && adjusted > MinFoodPrice) adjusted--;
            else if (stance == RulerEconomicStance.Extractive) adjusted++;

            return Math.Max(MinFoodPrice, Math.Min(MaxFoodPrice, adjusted));
        }

        public static int EquipmentPrice(
            int itemValue, int nativeGoldCost, int foodTotal, int population,
            float tradeProsperity, RulerEconomicStance stance)
        {
            int raw = Math.Max(itemValue, nativeGoldCost);
            if (raw <= 0) raw = 4;
            int price = Math.Max(MinEquipmentPrice, (raw * 2 + 2) / 3);

            int pop = Math.Max(1, population);
            int food = Math.Max(0, foodTotal);
            int perCapitaX10 = (int)Math.Min(1000L, (long)food * 10L / pop);
            if (perCapitaX10 < 10) price = (price * 13) / 10;
            else if (perCapitaX10 >= 60 && price > MinEquipmentPrice) price = (price * 9) / 10;

            if (tradeProsperity >= 75f && price > MinEquipmentPrice) price = Math.Max(MinEquipmentPrice, price - 1);
            else if (tradeProsperity >= 0f && tradeProsperity <= 25f) price += 1;

            if (stance == RulerEconomicStance.Extractive) price = (price * 115 + 99) / 100;
            else if (stance == RulerEconomicStance.Generous && price > MinEquipmentPrice) price = (price * 9) / 10;

            return Math.Max(MinEquipmentPrice, Math.Min(MaxEquipmentPrice, price));
        }

        public static ReliefFundingSource SelectFoodRelief(
            int citizenMoney, int foodPrice, bool foodReliefPolicyActive,
            RulerEconomicStance stance, int cityGold, int cityReserve,
            int royalGold, int royalReserve, out int subsidy)
        {
            subsidy = 0;
            if (foodPrice <= 0 || citizenMoney >= foodPrice)
                return ReliefFundingSource.None;
            if (stance == RulerEconomicStance.Extractive && !foodReliefPolicyActive)
                return ReliefFundingSource.None;
            if (!foodReliefPolicyActive && stance != RulerEconomicStance.Generous)
                return ReliefFundingSource.None;

            int needed = foodPrice - Math.Max(0, citizenMoney);
            if (needed <= 0) return ReliefFundingSource.None;

            if (cityGold >= 0 && cityReserve >= 0 && cityGold - cityReserve >= needed)
            {
                subsidy = needed;
                return ReliefFundingSource.Municipal;
            }
            if (foodReliefPolicyActive && royalGold >= 0 && royalReserve >= 0 &&
                royalGold - royalReserve >= needed)
            {
                subsidy = needed;
                return ReliefFundingSource.Royal;
            }
            return ReliefFundingSource.None;
        }

        public static int CorruptionSkim(
            int marketRevenue, RulerEconomicStance leaderStance,
            bool parliamentOversight, bool honestKing, int leaderMoney)
        {
            if (marketRevenue < 3 || leaderStance != RulerEconomicStance.Extractive)
                return 0;
            if (leaderMoney < 0 || leaderMoney >= VerifiedWalletTransfer.NativeCashCap)
                return 0;
            if (parliamentOversight || honestKing)
                return 0;
            return 1;
        }

        public static int CityEconomicLoyaltyDelta(
            int foodTotal, int population, int sampledAdults,
            int destituteAdults, int affluentAdults,
            bool payrollActive, bool reliefActive, int recentSkims)
        {
            if (population <= 0) return 0;
            int delta = 0;
            int perCapitaX10 = (int)Math.Min(1000L, (long)Math.Max(0, foodTotal) * 10L / population);

            if (foodTotal <= 0) delta -= 10;
            else if (perCapitaX10 < 10) delta -= 6;
            else if (perCapitaX10 >= 40) delta += 3;

            if (sampledAdults >= 4)
            {
                int destitutePct = (Math.Max(0, destituteAdults) * 100) / sampledAdults;
                int affluentPct = (Math.Max(0, affluentAdults) * 100) / sampledAdults;
                if (destitutePct >= 75) delta -= 6;
                else if (destitutePct >= 50) delta -= 3;
                if (affluentPct >= 40) delta += 5;
                else if (affluentPct >= 20) delta += 2;
            }

            if (payrollActive) delta += 2;
            if (reliefActive && perCapitaX10 < 20) delta += 3;

            if (recentSkims > 0)
                delta -= Math.Min(8, recentSkims * 2);

            return Math.Max(MinLoyaltyPenalty, Math.Min(MaxLoyaltyBonus, delta));
        }
    }
}

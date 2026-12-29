using System;
using System.Collections.Generic;

namespace DivineDynasties.CivicPayroll
{
    public readonly struct MarketOffer
    {
        public readonly int CurrentValue;
        public readonly int CandidateValue;
        public readonly int Price;

        public MarketOffer(int currentValue, int candidateValue, int price)
        {
            CurrentValue = currentValue;
            CandidateValue = candidateValue;
            Price = price;
        }
    }

    public static class PersonalMarket
    {
        public const int DefaultFoodCushion = 2;
        public const int MinCraftCommissionSavings = 14;

        public static bool CanAffordUpgrade(
            int citizenMoney, int currentItemValue, int candidateItemValue,
            int price, int foodCushion = DefaultFoodCushion)
        {
            if (citizenMoney <= 0 || price <= 0 || foodCushion < 0)
                return false;
            if (candidateItemValue <= currentItemValue)
                return false;
            return citizenMoney - price >= foodCushion;
        }

        public static bool TrySelectBestAffordable(
            IReadOnlyList<MarketOffer> offers, int citizenMoney,
            int foodCushion, out int chosenIndex)
        {
            chosenIndex = -1;
            if (offers == null || offers.Count == 0 || citizenMoney <= 0 || foodCushion < 0)
                return false;

            int bestGain = 0;
            int bestPrice = int.MaxValue;
            for (int i = 0; i < offers.Count; i++)
            {
                var offer = offers[i];
                if (!CanAffordUpgrade(citizenMoney, offer.CurrentValue, offer.CandidateValue, offer.Price, foodCushion))
                    continue;
                int gain = offer.CandidateValue - offer.CurrentValue;
                if (gain > bestGain || (gain == bestGain && offer.Price < bestPrice))
                {
                    bestGain = gain;
                    bestPrice = offer.Price;
                    chosenIndex = i;
                }
            }
            return chosenIndex >= 0;
        }

        public static bool CanCommissionCraft(
            int citizenMoney, int commissionPrice, bool cityHasResources,
            int foodCushion = DefaultFoodCushion)
        {
            if (!cityHasResources || commissionPrice <= 0 || foodCushion < 0)
                return false;
            return citizenMoney >= MinCraftCommissionSavings &&
                   citizenMoney - commissionPrice >= foodCushion;
        }
    }
}

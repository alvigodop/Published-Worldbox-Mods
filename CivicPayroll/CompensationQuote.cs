using System;

namespace DivineDynasties.CivicPayroll
{
    // Quotes only. Existing native payroll authority owns and settles actual work.
    internal static class CompensationQuote
    {
        internal const int FlatRate = 1, MaximumRate = 4;

        internal static int Rate(bool adoptedBand, string nativeProfession)
        {
            if (!adoptedBand) return FlatRate;
            switch (nativeProfession)
            {
                case "miner": return 2;
                case "miner_deposit": return 3;
                default: return FlatRate;
            }
        }

        internal static int CareerRate(bool adoptedBand, string nativeProfession, int actorLevel, bool seniorityEnabled)
        {
            if (!adoptedBand) return FlatRate;
            int baseRate;
            switch (nativeProfession)
            {
                case "miner_deposit": baseRate = 3; break;
                case "miner":
                case "builder":
                case "road_builder": baseRate = 2; break;
                default: baseRate = FlatRate; break;
            }
            if (seniorityEnabled && actorLevel >= 5)
                baseRate = Math.Min(MaximumRate, baseRate + 1);
            return baseRate;
        }

        // One full wage or no transfer. A shared wage of at least two has both
        // donors; the odd unit goes to the crown. Neither payer can compensate
        // for the other if it cannot fund its own share above reserve.
        internal static bool TryShares(int wage, int localGold, int localReserve,
            int exactLocalSlot, int royalGold, int royalReserve, int workerCash,
            out int city, out int crown)
        {
            city = crown = 0;
            if (wage < 2 || wage > MaximumRate || localGold < 0 || localReserve < 0 ||
                exactLocalSlot < 0 || exactLocalSlot > localGold || royalGold < 0 || royalReserve < 0 ||
                workerCash < 0 || workerCash > VerifiedWalletTransfer.NativeCashCap - wage)
                return false;
            int localPart = wage / 2;
            int royalPart = wage - localPart;
            if (localGold - localReserve < localPart || exactLocalSlot < localPart ||
                royalGold - royalReserve < royalPart) return false;
            city = localPart;
            crown = royalPart;
            return true;
        }
    }
}
using System;

namespace DivineDynasties.Credit
{
    // Pure rule for future integration with the existing Native City stock transfer.
    // Amounts are quotes only. Neither function grants funds or changes persistent debt.
    internal static class ConstructionCreditTerms
    {
        internal const int TrancheCap = 25;
        internal static int Quote(int projectGold, int borrowerGold, int borrowerReserve,
            int lenderGold, int lenderReserve, bool sameCurrentRealm,
            bool eligibleProject, bool existingDebt, bool ownedBoth)
        {
            if (!sameCurrentRealm || !eligibleProject || existingDebt || !ownedBoth ||
                projectGold <= 0 || borrowerGold < 0 || borrowerReserve < 0 || lenderGold < 0 || lenderReserve < 0)
                return 0;
            // This does not earmark funds. Application must pair the verified transfer with the
            // exact admitted construction spend, or compensate the transfer and record no debt.
            int available = Math.Max(0, borrowerGold - borrowerReserve);
            int gap = Math.Max(0, projectGold - available);
            int free = Math.Max(0, lenderGold - lenderReserve);
            return gap > 0 && gap <= TrancheCap && free >= gap && borrowerGold <= int.MaxValue-gap ? gap : 0;
        }

        internal static int Due(int outstandingPrincipal, int observedAcceptedProductionGold,
            int borrowerGold, int borrowerReserve, int lenderReceiveCapacity,
            bool exactSavedOwners, bool newNativeCredit)
        {
            if (!exactSavedOwners || !newNativeCredit || outstandingPrincipal <= 0 ||
                observedAcceptedProductionGold <= 0 || borrowerGold < 0 || borrowerReserve < 0 ||
                lenderReceiveCapacity <= 0) return 0;
            return Math.Min(outstandingPrincipal, Math.Min(observedAcceptedProductionGold / 2,
                Math.Min(Math.Max(0, borrowerGold - borrowerReserve), lenderReceiveCapacity)));
        }
    }
}


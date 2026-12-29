namespace DivineDynasties.CivicPayroll
{
    internal enum ExtractionWageMode { Off, ExplicitLegacy, Parliament }

    internal enum ExtractionWageSponsor { None, LocalLeader, KingPersonalCash, RoyalTreasury, MunicipalGold }

    internal static class ExtractionWagePolicy
    {
        internal static ExtractionWageMode Select(bool legacy, bool parliament)
        {
            if (parliament) return ExtractionWageMode.Parliament;
            return legacy ? ExtractionWageMode.ExplicitLegacy : ExtractionWageMode.Off;
        }

        internal static ExtractionWageSponsor EffectiveSponsor(ExtractionWageMode mode, int? currentOrdinance)
        {
            if (mode == ExtractionWageMode.ExplicitLegacy) return ExtractionWageSponsor.LocalLeader;
            if (mode != ExtractionWageMode.Parliament) return ExtractionWageSponsor.None;
            switch (currentOrdinance)
            {
                case 1: return ExtractionWageSponsor.LocalLeader;
                case 2: return ExtractionWageSponsor.KingPersonalCash;
                case 3: return ExtractionWageSponsor.RoyalTreasury;
                case 4: return ExtractionWageSponsor.MunicipalGold;
                default: return ExtractionWageSponsor.None;
            }
        }
    }
}

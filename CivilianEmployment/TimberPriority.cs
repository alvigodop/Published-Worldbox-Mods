namespace DivineDynasties.CivilianEmployment
{
    public static class TimberPriority
    {
        // Unit: native stockpile resource counts. No manufactured work slots.
        public const int DeficitBelow = 8;

        public static bool Prefer(int wood, bool foodAvailable, bool woodSlotAvailable)
        {
            return wood >= 0 && wood < DeficitBelow && foodAvailable && woodSlotAvailable;
        }
    }
}

using System;

namespace DivineDynasties.CivilianResponse
{
    public static class ReadingAccess
    {
        // This is an additional native-read eligibility band, not a replacement
        // for the existing threshold. Keep the new book search bounded.
        public static bool InPilotBand(float intelligence)
        {
            return intelligence >= 4f && intelligence <= 5f;
        }

        public static bool WithinBookBudget(int bookCount)
        {
            return bookCount > 0 && bookCount <= 64;
        }
    }

    internal static class NativeReadingAccess
    {
        private const string Decision = "try_to_read";
        private const string StockLaunch = "<initDecisionsCivs>b__18_2";

        // Return true exactly once per newly bound native asset.
        internal static bool Bind(DecisionsLibrary library)
        {
            DecisionAsset reading = null;
            foreach (DecisionAsset candidate in library.list)
            {
                if (candidate == null || candidate.id != Decision)
                    continue;
                if (reading != null)
                    return false;
                reading = candidate;
            }

            DecisionAction native = reading?.action_check_launch;
            if (native == null || !reading.only_adult || native.GetInvocationList().Length != 1 ||
                native.Method.Name != StockLaunch ||
                native.Method.DeclaringType?.DeclaringType != typeof(DecisionsLibrary))
                return false;

            reading.action_check_launch = actor =>
            {
                if (actor == null)
                    return false;
                if (native(actor))
                    return true;

                City city = actor.city;
                var stats = actor.stats;
                return city != null && stats != null &&
                    ReadingAccess.InPilotBand(stats["intelligence"]) &&
                    ReadingAccess.WithinBookBudget(city.countBooks()) &&
                    city.hasBooksToRead(actor);
            };
            return true;
        }
    }
}

using System;

namespace DivineDynasties.CivilianResponse
{
    public static class CivicWorkExperienceAward
    {
        // Cap follows the installed productive builder-completion observer.
        public static int AfterWork(int configured, bool beforeDesired, bool afterDesired, bool xpUnchanged) =>
            configured > 0 && !beforeDesired && afterDesired && xpUnchanged ? Math.Min(20, configured) : 0;
    }
}

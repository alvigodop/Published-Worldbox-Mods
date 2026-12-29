using System;

namespace DivineDynasties.CivilianResponse
{
    // Retain normal response for isolated fires; prioritize concurrent incidents
    // without changing the native decision's priority layer.
    public static class FirePriority
    {
        public static float Apply(float nativeWeight, int reportedFireTasks)
        {
            if (reportedFireTasks < 2 || nativeWeight <= 0f ||
                float.IsNaN(nativeWeight) || float.IsInfinity(nativeWeight))
                return nativeWeight;
            int additional = Math.Min(reportedFireTasks - 1, 4);
            float scaled = nativeWeight * (1f + 0.25f * additional);
            return float.IsInfinity(scaled) ? nativeWeight : scaled;
        }
    }
}

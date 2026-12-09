using System;

namespace DivineDynasties.FirstContact
{
    internal static class StrictContactPolicy
    {
        internal static bool Known(bool forward, bool reciprocal)
        {
            return forward && reciprocal;
        }

        internal static bool Adjacent(int x, int y, int otherX, int otherY)
        {
            return Math.Abs((long)x - otherX) + Math.Abs((long)y - otherY) == 1;
        }
    }
}

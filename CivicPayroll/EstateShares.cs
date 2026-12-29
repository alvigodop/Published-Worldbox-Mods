using System;
using System.Collections.Generic;

namespace DivineDynasties.CivicPayroll
{
    internal static class EstateShares
    {
        internal const int MaxHeirs = 16;
        internal struct Child
        {
            internal long Id;
            internal int Cash;
        }
        internal struct Share
        {
            internal long Id;
            internal int Amount;
        }

        // Equal shares among the bounded admitted direct children. The native
        // cap leaves excess in the original estate rather than favoring others.
        internal static List<Share> Plan(int cash, List<Child> children)
        {
            if (cash < 1 || cash > VerifiedWalletTransfer.NativeCashCap ||
                children == null || children.Count == 0 || children.Count > MaxHeirs)
                return null;

            var order = new List<Child>(children);
            order.Sort((left, right) => left.Id.CompareTo(right.Id));
            var shares = new List<Share>(order.Count);
            int each = cash / order.Count;
            int remainder = cash % order.Count;
            long seen = 0;
            foreach (var child in order)
            {
                if (child.Id <= seen || child.Cash < 0 || child.Cash > VerifiedWalletTransfer.NativeCashCap)
                    return null;
                seen = child.Id;
                var entitlement = each + (remainder-- > 0 ? 1 : 0);
                int amount = Math.Min(entitlement, VerifiedWalletTransfer.NativeCashCap - child.Cash);
                if (amount > 0)
                    shares.Add(new Share { Id = child.Id, Amount = amount });
            }
            return shares;
        }
    }
}

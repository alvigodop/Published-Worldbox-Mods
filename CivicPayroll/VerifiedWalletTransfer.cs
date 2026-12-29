using System;

namespace DivineDynasties.CivicPayroll
{
    // Reuses the retained Divine Dynasties Batch 2 wallet ledger.
    internal sealed class VerifiedWalletTransfer
    {
        internal enum Status { Invalid, Transferred, Reconciled, Hold }
        internal const int NativeCashCap = 99999; // build 719 Actor.addMoney, exact pinned IL
        private bool held;

        internal Status Move(int requested, Func<bool> ownsCurrentPair,
            Func<int> readDonor, Func<int> readRecipient, Action<int> applyDonor, Action<int> applyRecipient,
            int donorMaximum = NativeCashCap, int donorReserve = 0)
        {
            if (held) return Status.Hold;
            int donor, recipient;
            if (requested <= 0 || donorMaximum < 0 || donorReserve < 0 ||
                donorReserve > donorMaximum || !Owns(ownsCurrentPair)) return Status.Invalid;
            try { donor = readDonor(); recipient = readRecipient(); }
            catch { return Status.Invalid; }
            if (donor < 0 || donor > donorMaximum || recipient < 0 || recipient > NativeCashCap)
                return Status.Invalid;
            int amount = Math.Min(requested, Math.Min(Math.Max(0, donor - donorReserve), NativeCashCap - recipient));
            if (amount <= 0 || !Owns(ownsCurrentPair)) return Status.Invalid;

            try
            {
                applyDonor(-amount);
                if (Owns(ownsCurrentPair) && readDonor() == donor - amount && readRecipient() == recipient)
                {
                    applyRecipient(amount);
                    if (Owns(ownsCurrentPair) && readDonor() == donor - amount && readRecipient() == recipient + amount)
                        return Status.Transferred;
                }
            }
            catch { /* A native call can throw after writing money, so reconcile from readback. */ }

            try
            {
                if (!Owns(ownsCurrentPair)) return Hold();
                int d = readDonor(), r = readRecipient();
                if (d < donor - amount || d > donor || r < recipient || r > recipient + amount)
                    return Hold(); // Difference cannot be attributed to the bounded transfer.
                if (r > recipient) applyRecipient(recipient - r);
                if (!Owns(ownsCurrentPair) || readRecipient() != recipient || readDonor() != d)
                    return Hold(); // Never refund while the corresponding credit might remain.
                if (d < donor) applyDonor(donor - d);
                if (Owns(ownsCurrentPair) && readRecipient() == recipient && readDonor() == donor)
                    return Status.Reconciled;
            }
            catch { }
            return Hold();
        }

        private static bool Owns(Func<bool> check)
        {
            try { return check != null && check(); }
            catch { return false; }
        }

        private Status Hold()
        {
            held = true;
            return Status.Hold;
        }
    }
}

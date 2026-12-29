using System;

namespace DivineDynasties.CivicPayroll
{
    // One explicit confirmation, never automatic or replayable after any attempt.
    internal sealed class CivicBankApproval
    {
        private readonly double start, end;
        private readonly Func<bool> unchanged;
        private readonly Func<VerifiedWalletTransfer.Status> transfer;
        private bool spent;
        internal CivicBankApproval(double now, Func<bool> unchanged, Func<VerifiedWalletTransfer.Status> transfer)
        {
            start=now; end=now+30;
            this.unchanged=unchanged;
            this.transfer=transfer;
        }
        internal bool Pending(double now) => !spent && !double.IsNaN(now) && !double.IsInfinity(now) && now >= start && now <= end;
        internal void Cancel() { spent=true; }
        internal VerifiedWalletTransfer.Status Confirm(double now)
        {
            bool allowed=Pending(now);
            spent=true;
            return allowed && unchanged() ? transfer() : VerifiedWalletTransfer.Status.Invalid;
        }
    }
}


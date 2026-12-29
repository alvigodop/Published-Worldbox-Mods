using System;

namespace DivineDynasties.CivicPayroll
{
    // Adapts two exact donor accounts to the existing single settlement ledger.
    // This object is owned by one productive-work witness and is never reused.
    internal sealed class SharedCompensationDonor
    {
        private readonly int cityShare, crownShare, cityBefore, crownBefore;
        private readonly Func<bool> owns;
        private readonly Func<int> readCity, readCrown;
        private readonly Action<int> cityAdjust, crownAdjust;
        private bool began;
        private int requested { get { return cityShare + crownShare; }}

        internal SharedCompensationDonor(int cityShare, int crownShare, Func<bool> owns,
            Func<int> city, Func<int> crown, Action<int> cityAdjust, Action<int> crownAdjust)
        {
            if (cityShare <= 0 || crownShare <= 0 || cityShare > CompensationQuote.MaximumRate ||
                crownShare > CompensationQuote.MaximumRate - cityShare) throw new ArgumentOutOfRangeException();
            this.cityShare = cityShare;
            this.crownShare = crownShare;
            this.owns = owns;
            readCity = city;
            readCrown = crown;
            this.cityAdjust = cityAdjust;
            this.crownAdjust = crownAdjust;
            if (!owns()) throw new InvalidOperationException("Payroll owner changed.");
            cityBefore = city();
            crownBefore = crown();
            if (cityBefore < cityShare || crownBefore < crownShare)
                throw new InvalidOperationException("Payroll accounts are not funded.");
        }

        private void Deltas(out int city, out int crown)
        {
            if (!owns()) throw new InvalidOperationException("Payroll owner changed.");
            int a = readCity(), b = readCrown();
            if (a > cityBefore || a < cityBefore - cityShare ||
                b > crownBefore || b < crownBefore - crownShare)
                throw new InvalidOperationException("An unrelated payroll balance change requires a hold.");
            city = cityBefore - a;
            crown = crownBefore - b;
        }

        internal int Balance()
        {
            int a,b; Deltas(out a, out b);
            return requested - a - b;
        }

        internal void Adjust(int amount)
        {
            int a,b; Deltas(out a, out b);
            if (amount == -requested && !began && a == 0 && b == 0)
            {
                began = true;
                cityAdjust(-cityShare);
                Deltas(out a, out b);
                if (a != cityShare || b != 0) throw new InvalidOperationException("City debit did not reconcile.");
                crownAdjust(-crownShare);
                Deltas(out a, out b);
                if (a != cityShare || b != crownShare) throw new InvalidOperationException("Royal debit did not reconcile.");
                return;
            }
            if (amount > 0 && began && amount == a + b)
            {
                // The existing wallet ledger calls this only after an
                // attributed recipient credit has been verified absent.
                if (b > 0) crownAdjust(b);
                int checkedA,checkedB; Deltas(out checkedA, out checkedB);
                if (checkedA != a || checkedB != 0) throw new InvalidOperationException("Royal refund did not reconcile.");
                if (a > 0) cityAdjust(a);
                Deltas(out checkedA, out checkedB);
                if (checkedA != 0 || checkedB != 0) throw new InvalidOperationException("City refund did not reconcile.");
                return;
            }
            throw new InvalidOperationException("Unexpected shared payroll transaction amount.");
        }
    }
}
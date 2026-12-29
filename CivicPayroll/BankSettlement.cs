using System;

namespace DivineDynasties.CivicPayroll
{
    internal sealed class BankEndpoint
    {
        internal readonly Func<int> Read;
        internal readonly Action<int> Apply;
        internal readonly Func<bool> IsFinal, IsOriginal;

        internal BankEndpoint(Func<int> read, Action<int> apply, Func<bool> final, Func<bool> original)
        { Read=read; Apply=apply; IsFinal=final; IsOriginal=original; }

        internal static BankEndpoint State(Func<string> read, Action<string> write, BankBook before, BankBook after)
        {
            string original=before.Encode(), final=after.Encode();
            string Current() => read() ?? "1;0";
            int expected=after.Cash-before.Cash;
            int ReadExact()
            {
                string current=Current();
                if (current == original) return before.Cash;
                if (current == final) return after.Cash;
                throw new InvalidOperationException("Unexpected bank rows during wallet readback.");
            }
            return new BankEndpoint(ReadExact, change => {
                // Exact row readback prevents an unseen balance/customer write from being overwritten.
                if (change == expected && Current() == original) write(final);
                else if (change == -expected && Current() == final) write(original);
                else throw new InvalidOperationException("Bank state changed during settlement.");
            }, () => Current() == final, () => Current() == original);
        }

        internal static BankEndpoint Wallet(Func<int> read, Action<int> write, int before, int after) =>
            new BankEndpoint(read, write, () => read()==after, () => read()==before);
    }

    internal static class BankSettlement
    {
        // Uses the one installed cash ledger, including its verified reverse/hold behavior.
        internal static VerifiedWalletTransfer.Status Move(VerifiedWalletTransfer ledger, int amount,
            Func<bool> owns, BankEndpoint donor, BankEndpoint recipient)
        {
            if (!donor.IsOriginal() || !recipient.IsOriginal()) return VerifiedWalletTransfer.Status.Invalid;
            var result=ledger.Move(amount, owns, donor.Read, recipient.Read, donor.Apply, recipient.Apply);
            if (result == VerifiedWalletTransfer.Status.Transferred)
                return donor.IsFinal() && recipient.IsFinal() ? result : VerifiedWalletTransfer.Status.Hold;
            if (result == VerifiedWalletTransfer.Status.Reconciled || result == VerifiedWalletTransfer.Status.Invalid)
                return donor.IsOriginal() && recipient.IsOriginal() ? result : VerifiedWalletTransfer.Status.Hold;
            return result;
        }
    }
}


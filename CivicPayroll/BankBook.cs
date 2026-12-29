using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DivineDynasties.CivicPayroll
{
    // Internal banking primitives; no scheduler, money creation, interest or treasury funding.
    internal enum BankOperation { Deposit, Withdraw, Borrow, Repay, LendRealm, RepayRealm }

    internal sealed class BankBook
    {
        internal const int Limit = VerifiedWalletTransfer.NativeCashCap;
        internal const int MaxRows = 128;
        internal int Cash;
        internal readonly SortedDictionary<string,int> Rows = new SortedDictionary<string,int>(StringComparer.Ordinal);

        internal int At(string k) { return Rows.TryGetValue(k, out int n) ? n : 0; }
        internal static string Key(char side, long id) => side + id.ToString(CultureInfo.InvariantCulture);
        internal static bool ValidId(long id) => id > 0;
        internal BankBook Copy() => Parse(Encode());
        internal string Encode() => "1;" + Cash.ToString(CultureInfo.InvariantCulture) +
            string.Concat(Rows.Select(x => ";" + x.Key + "=" + x.Value.ToString(CultureInfo.InvariantCulture)));
        internal static BankBook Parse(string text)
        {
            if (text == null) return new BankBook();
            if (text.Length > 4096) throw new FormatException("Bank field exceeds bound.");
            var parts = text.Split(';');
            if (parts.Length < 2 || parts.Length > MaxRows + 2 || parts[0] != "1" ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int cash))
                throw new FormatException("Unsupported bank data.");
            var book = new BankBook {Cash = cash};
            foreach (var row in parts.Skip(2))
            {
                var p = row.Split('=');
                if (p.Length != 2 || p[0].Length < 2 || "DPOL".IndexOf(p[0][0]) < 0 ||
                    !long.TryParse(p[0].Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out long id) || !ValidId(id) || p[0] != Key(p[0][0],id) ||
                    !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int balance) ||
                    balance <= 0 || balance > Limit || book.Rows.ContainsKey(p[0]))
                    throw new FormatException("Invalid bank balance row.");
                book.Rows.Add(p[0], balance);
            }
            if (book.Encode() != text || !book.Valid()) throw new FormatException("Bank field does not reconcile.");
            return book;
        }
        internal void Adjust(char side,long id,int delta)
        {
            string key=Key(side,id);
            int next=At(key)+delta;
            if(next==0) Rows.Remove(key); else Rows[key]=next;
        }
        internal bool Valid()
        {
            if (Cash < 0 || Cash > Limit || Rows.Count > MaxRows ||
                Rows.Values.Any(n => n <= 0 || n > Limit)) return false;
            int credit = Cash + Rows.Where(x => x.Key[0] == 'P' || x.Key[0] == 'O').Sum(x => x.Value);
            int liability = Rows.Where(x => x.Key[0] == 'D' || x.Key[0] == 'L').Sum(x => x.Value);
            return credit == liability && credit <= Limit;
        }
    }

    internal static class BankPlan
    {
        internal static BankBook Person(BankBook bank, BankOperation op, long id, int amount)
        {
            if (!BankBook.ValidId(id) || amount < 1 || amount > BankBook.Limit) return null;
            var b = bank.Copy();
            switch(op)
            {
                case BankOperation.Deposit:  b.Cash += amount; b.Adjust('D',id,amount); break;
                case BankOperation.Withdraw: b.Cash -= amount; b.Adjust('D',id,-amount); break;
                case BankOperation.Borrow:   b.Cash -= amount; b.Adjust('P',id,amount); break;
                case BankOperation.Repay:   b.Cash += amount; b.Adjust('P',id,-amount); break;
                default: return null;
            }
            return b.Valid() ? b : null;
        }

        internal static bool Realm(BankBook creditor, BankBook debtor, long creditorId, long debtorId,
            BankOperation op, int amount, out BankBook nextCreditor, out BankBook nextDebtor)
        {
            nextCreditor = nextDebtor = null;
            if (!BankBook.ValidId(creditorId) || !BankBook.ValidId(debtorId) || creditorId == debtorId ||
                amount < 1 || amount > BankBook.Limit || (op != BankOperation.LendRealm && op != BankOperation.RepayRealm))
                return false;
            if (creditor.At(BankBook.Key('O',debtorId)) != debtor.At(BankBook.Key('L',creditorId)))
                return false;
            int change = op == BankOperation.LendRealm ? amount : -amount;
            var a=creditor.Copy(); var b=debtor.Copy();
            a.Cash -= change; a.Adjust('O',debtorId,change);
            b.Cash += change; b.Adjust('L',creditorId,change);
            if (!a.Valid() || !b.Valid()) return false;
            nextCreditor=a; nextDebtor=b; return true;
        }
    }
}


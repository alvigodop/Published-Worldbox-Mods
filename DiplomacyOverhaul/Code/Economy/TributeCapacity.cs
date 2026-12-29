using System;

namespace DiplomacyOverhaul
{
    // Existing tribute arithmetic only; this creates no balances and adds no event owner.
    internal static class TributeCapacity
    {
        internal const int ActorCap=99999;
        internal struct Parts
        {
            internal int Tribute,CityGold,PayerCash,RulerLoot,RoyalIncome;
        }

        internal static bool CanFit(int before,int credit,int cap) =>
            before>=0 && credit>=0 && cap>=0 && before<=cap && credit<=cap-before;

        internal static bool TryQuote(int loot,float taxRate,bool hasKing,out Parts parts)
        {
            parts=default;
            if (loot<=0 || loot>ActorCap || float.IsNaN(taxRate) || float.IsInfinity(taxRate) ||
                taxRate<0 || taxRate>1) return false;
            var tribute=(int)(loot*taxRate);
            var rest=loot-tribute;
            var toCity=(int)(rest*0.5f);
            var toKing=hasKing?(int)(tribute*Treasury.KingShare):0;
            parts=new Parts{Tribute=tribute,CityGold=toCity,PayerCash=rest-toCity,
                            RulerLoot=toKing,RoyalIncome=tribute-toKing};
            return true;
        }
    }
}


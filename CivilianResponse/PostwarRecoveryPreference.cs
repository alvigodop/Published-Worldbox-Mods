using System;
using System.Collections.Generic;

namespace DivineDynasties.CivilianResponse {
    // Pure policy: no game mutation or ownership of construction. Runtime caller must
    // supply native eligibility, exact live identity, peace and intact site proof.
    internal sealed class PostwarRecoveryPreference {
        internal const int PerCityLimit = 8;
        private readonly List<Loss> losses = new List<Loss>(PerCityLimit);
        internal int Count { get { return losses.Count; } }
        private sealed class Loss {
            internal long Building, War;
            internal string Asset;
            internal double At;
        }
        internal bool Observe(long building, long war, string asset, double now) {
            if (building <= 0 || war <= 0 || String.IsNullOrWhiteSpace(asset)
                || Double.IsNaN(now) || Double.IsInfinity(now) || now < 0)
                return false;
            foreach (Loss row in losses)
                if (row.Building == building) return false;
            if (losses.Count >= PerCityLimit) return false;
            losses.Add(new Loss { Building = building, War = war, Asset = asset, At = now });
            return true;
        }
        internal bool TryPreferred<T>(IList<T> nativeEligible, Func<T, string> assetOf,
            Func<long, bool> peaceVerified, Func<long, bool> clearedAndStillOwned,
            double now, double maxAge, out T candidate, out long loss) {
            candidate = default(T);
            loss = 0;
            if (nativeEligible == null || assetOf == null || peaceVerified == null ||
                clearedAndStillOwned == null || Double.IsNaN(now) || Double.IsInfinity(now) ||
                Double.IsNaN(maxAge) || Double.IsInfinity(maxAge) || maxAge <= 0)
                return false;
            foreach (Loss row in losses) {
                if (now < row.At || now - row.At > maxAge || !peaceVerified(row.War) ||
                    !clearedAndStillOwned(row.Building)) continue;
                int match = -1;
                for (int i = 0; i < nativeEligible.Count; i++) {
                    if (!String.Equals(assetOf(nativeEligible[i]), row.Asset, StringComparison.Ordinal)) continue;
                    if (match >= 0) { match = -2; break; }
                    match = i;
                }
                if (match < 0) continue;
                candidate = nativeEligible[match];
                loss = row.Building;
                return true;
            }
            return false;
        }
        internal bool AcknowledgeCompleted(long loss, long replacement, string asset) {
            if (loss <= 0 || replacement <= 0 || loss == replacement) return false;
            for (int i = 0; i < losses.Count; i++) {
                if (losses[i].Building != loss || !String.Equals(losses[i].Asset, asset, StringComparison.Ordinal)) continue;
                losses.RemoveAt(i);
                return true;
            }
            return false;
        }
        internal void Expire(double now, double maxAge) {
            if (Double.IsNaN(now) || Double.IsInfinity(now) || Double.IsNaN(maxAge) ||
                Double.IsInfinity(maxAge) || maxAge <= 0) return;
            losses.RemoveAll(row => now < row.At || now - row.At > maxAge);
        }
    }
}

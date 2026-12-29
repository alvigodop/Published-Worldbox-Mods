using System;
using System.Threading;
using UnityEngine;

namespace DivineDynasties.CivicPayroll
{
    // One process-local authority for both optional uses of the native wallet.
    // No pending payment survives a save, reload or world replacement.
    internal static class CashSettlementAuthority
    {
        internal static int MainThread;
        internal static bool Paying;
        private static bool held;
        internal static bool Blocked => held || Paying;
        internal static readonly VerifiedWalletTransfer Ledger = new VerifiedWalletTransfer();

        internal static bool WorldReady() => Thread.CurrentThread.ManagedThreadId == MainThread &&
            Config.game_loaded && !SmoothLoader.isLoading() && World.world?.map_stats != null;

        internal static void Hold(Exception error)
        {
            if (held) return;
            held = true;
            Debug.LogError("[CivicPayroll] Paused for this process; no uncertain payment may be replayed. " +
                (error == null ? "Native cash could not be reconciled." : error.GetType().Name + ": " + error.Message));
        }
    }
}

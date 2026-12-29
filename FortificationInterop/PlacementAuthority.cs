using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    public enum CleanupDecision { Unproven, ForeignOwner, ConflictingEvidence, Allowed }

    // Ownership of a missing wall is not inferred from its current terrain.
    // A known-empty slot must be witnessed explicitly by the owned fixture.
    public sealed class PlacementAuthority
    {
        private readonly object loadIdentity;
        private readonly Dictionary<long, Slot> slots = new Dictionary<long, Slot>();

        private struct Slot
        {
            public long City;
            public Provider Owner;
        }

        public PlacementAuthority(object loadIdentity)
        {
            this.loadIdentity = loadIdentity ?? throw new ArgumentNullException(nameof(loadIdentity));
        }

        private static bool Real(Provider provider) =>
            provider == Provider.Frontiers || provider == Provider.WallsAndSieges;

        public bool Attest(object currentLoad, long city, long tile, Provider owner)
        {
            if (!ReferenceEquals(loadIdentity, currentLoad) || city <= 0 || tile < 0 ||
                (owner != Provider.None && !Real(owner))) return false;
            if (slots.TryGetValue(tile, out var old))
                return old.City == city && old.Owner == owner;
            slots.Add(tile, new Slot { City = city, Owner = owner });
            return true;
        }

        public bool AllowsPlacement(object currentLoad, long city, long tile, Provider caller, int policy)
        {
            if (!ReferenceEquals(loadIdentity, currentLoad) || !Real(caller) ||
                !slots.TryGetValue(tile, out var slot) || slot.City != city) return false;
            return slot.Owner == Provider.None ? Ownership.RequestedBuilder(policy) == caller : slot.Owner == caller;
        }

        // Current political policy is deliberately not consulted. The original
        // owner can retire a structure; an unclaimed tile has no cleanup owner.
        // Provider.None is unknown evidence, not evidence of an unowned tile.
        public CleanupDecision DecideCleanup(object currentLoad, long tile, Provider caller,
            Provider independentOwner)
        {
            if (!ReferenceEquals(loadIdentity, currentLoad) || !Real(caller) ||
                (independentOwner != Provider.None && !Real(independentOwner)) ||
                !slots.TryGetValue(tile, out var slot) || !Real(slot.Owner))
                return CleanupDecision.Unproven;

            if (Real(independentOwner) && independentOwner != slot.Owner)
                return CleanupDecision.ConflictingEvidence;

            return slot.Owner == caller ? CleanupDecision.Allowed : CleanupDecision.ForeignOwner;
        }

        public CleanupDecision DecideGateMutation(object currentLoad, long city, long tile,
            Provider caller, Provider independentOwner)
        {
            var decision = DecideCleanup(currentLoad, tile, caller, independentOwner);
            if (decision != CleanupDecision.Allowed) return decision;
            return city > 0 && slots[tile].City == city
                ? CleanupDecision.Allowed : CleanupDecision.ConflictingEvidence;
        }

        // No published claim is removed just because a provider dequeued a job.
        // The authorized original owner needs a separate successful native write
        // witness; absence of a wall alone is not enough to call this method.
        public bool ConfirmCleanup(object currentLoad, long tile, Provider caller, Provider independentOwner)
        {
            if (DecideCleanup(currentLoad, tile, caller, independentOwner) != CleanupDecision.Allowed)
                return false;
            return slots.Remove(tile); // Back to unknown, not implicitly unclaimed.
        }

        // Call only after independent observation of a successful native write.
        public bool ConfirmPlacement(object currentLoad, long city, long tile, Provider caller, int policy)
        {
            if (!AllowsPlacement(currentLoad, city, tile, caller, policy)) return false;
            slots[tile] = new Slot { City = city, Owner = caller };
            return true;
        }
    }
}

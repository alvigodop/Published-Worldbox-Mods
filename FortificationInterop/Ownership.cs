using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    public enum Provider { None, Frontiers, WallsAndSieges }
    public enum Order { Build, Repair, Gate, Siege, Cleanup }

    // A fresh scope represents one verified world load, not a save filename.
    // Structure keys in this stage are supplied by a verified witness, not raw tile types.
    public sealed class Ownership
    {
        private readonly object world;
        private readonly Dictionary<long, Provider> structures = new Dictionary<long, Provider>();

        public Ownership(object worldIdentity)
        {
            world = worldIdentity ?? throw new ArgumentNullException(nameof(worldIdentity));
        }

        public static Provider RequestedBuilder(int constructionPolicy)
        {
            // Pilot mapping only. Do not silently turn every existing policy into a wall switch.
            switch (constructionPolicy)
            {
                case 2: return Provider.Frontiers;       // Castle Doctrine
                case 3: return Provider.WallsAndSieges;  // Ring Doctrine
                default: return Provider.None;
            }
        }

        private static bool Known(Provider provider) =>
            provider == Provider.Frontiers || provider == Provider.WallsAndSieges;

        public bool CanBuild(object currentWorld, long city, int policy, Provider provider) =>
            ReferenceEquals(world, currentWorld) && city > 0 && Known(provider) &&
            RequestedBuilder(policy) == provider;

        // The policy reader is sampled once and exactly one provider may be invoked.
        // Call only from a known owned scheduler; this provides no claim on native hooks.
        public bool TryDispatchBuild(object currentWorld, long city, Func<int> readPolicy,
            Action frontiers, Action wallsAndSieges)
        {
            if (!ReferenceEquals(world, currentWorld) || city <= 0 || readPolicy == null ||
                frontiers == null || wallsAndSieges == null) return false;

            switch (RequestedBuilder(readPolicy()))
            {
                case Provider.Frontiers: frontiers(); return true;
                case Provider.WallsAndSieges: wallsAndSieges(); return true;
                default: return false;
            }
        }

        public bool RegisterWitnessedStructure(object currentWorld, long structure, Provider provider)
        {
            if (!ReferenceEquals(world, currentWorld) || structure <= 0 || !Known(provider))
                return false;
            if (structures.TryGetValue(structure, out var existing)) return existing == provider;
            structures.Add(structure, provider);
            return true;
        }

        public bool CanMaintain(object currentWorld, long structure, Provider provider, Order order)
        {
            if (!ReferenceEquals(world, currentWorld) || !Known(provider) ||
                (order != Order.Repair && order != Order.Gate && order != Order.Siege && order != Order.Cleanup))
                return false;
            return structures.TryGetValue(structure, out var owner) && owner == provider;
        }
    }
}

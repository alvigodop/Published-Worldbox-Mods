using System;
using System.Collections.Generic;

namespace DivineDynasties.CivilianEmployment
{
    // Stateless admission policy. The caller supplies native identities, pressure,
    // home and work vacancies, safe routes and protected-work state. This code cannot move anyone.
    internal static class ResidentDispatchPreference
    {
        internal sealed class Candidate
        {
            internal long Actor, Home, Destination, Realm, DestinationRealm;
            internal int Pressure, VacantHomes, PathCost;
            internal bool IdleCivilian, Protected, SameLandmass, NativeRoute, AlreadyInTransit;
            internal bool HasOpenOrdinaryWork;
        }

        internal static Candidate Choose(IList<Candidate> rankedInput)
        {
            if (rankedInput == null || rankedInput.Count > 64) return null;
            Candidate best = null;
            foreach (var c in rankedInput)
            {
                if (c == null || c.Actor <= 0 || c.Home <= 0 || c.Destination <= 0 ||
                    c.Home == c.Destination || c.Realm <= 0 || c.Realm != c.DestinationRealm ||
                    !c.IdleCivilian || c.Protected || !c.SameLandmass || !c.NativeRoute ||
                    c.AlreadyInTransit || c.Pressure <= 0 || c.VacantHomes <= 0 || c.PathCost <= 0) continue;
                if (best == null || Outranks(c, best)) best = c;
            }
            return best;
        }

        static bool Outranks(Candidate candidate, Candidate current)
        {
            if (candidate.Pressure != current.Pressure) return candidate.Pressure > current.Pressure;
            if (candidate.VacantHomes != current.VacantHomes) return candidate.VacantHomes > current.VacantHomes;
            if (candidate.HasOpenOrdinaryWork != current.HasOpenOrdinaryWork) return candidate.HasOpenOrdinaryWork;
            if (candidate.PathCost != current.PathCost) return candidate.PathCost < current.PathCost;
            if (candidate.Actor != current.Actor) return candidate.Actor < current.Actor;
            return candidate.Destination < current.Destination;
        }
    }
}

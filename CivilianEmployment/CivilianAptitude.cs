using System;
using System.Collections.Generic;

namespace DivineDynasties.CivilianEmployment
{
    public readonly struct WorkerProfile
    {
        public readonly int Stewardship;
        public readonly int Intelligence;
        public readonly int Warfare;
        public readonly int Level;
        public readonly bool Miner;
        public readonly bool Strong;
        public readonly bool Agile;
        public readonly bool Wise;
        public readonly bool EagleEyed;
        public readonly bool Peaceful;

        public WorkerProfile(
            int stewardship, int intelligence, int warfare, int level,
            bool miner, bool strong, bool agile, bool wise, bool eagleEyed, bool peaceful)
        {
            Stewardship = stewardship;
            Intelligence = intelligence;
            Warfare = warfare;
            Level = level;
            Miner = miner;
            Strong = strong;
            Agile = agile;
            Wise = wise;
            EagleEyed = eagleEyed;
            Peaceful = peaceful;
        }
    }

    public readonly struct OpenRole
    {
        public readonly string Id;
        public readonly int OpenSlots;
        public readonly int FilledSlots;

        public OpenRole(string id, int openSlots, int filledSlots)
        {
            Id = id;
            OpenSlots = openSlots;
            FilledSlots = filledSlots;
        }
    }

    // Pure aptitude-based hiring scorer for ordinary native jobs. Never creates
    // jobs or bypasses urgent/food/warrior lanes; breaks ties and steers idle
    // citizens toward open roles matching their real native stats and traits.
    public static class CivilianAptitude
    {
        public static int ScoreRole(string jobId, WorkerProfile worker)
        {
            if (string.IsNullOrEmpty(jobId)) return int.MinValue;
            int stew = Math.Max(0, worker.Stewardship);
            int intel = Math.Max(0, worker.Intelligence);
            int war = Math.Max(0, worker.Warfare);
            int lvlBonus = worker.Level >= 4 ? 1 : 0;

            switch (jobId)
            {
                case "miner_deposit":
                    return (worker.Miner ? 8 : 0) + (worker.Strong ? 3 : 0) + (war / 4) + lvlBonus;
                case "miner":
                    return (worker.Miner ? 6 : 0) + (worker.Strong ? 4 : 0) + (war / 4) + lvlBonus;
                case "woodcutter":
                    return (worker.Strong ? 4 : 0) + (worker.Agile ? 2 : 0) + (war / 5) + lvlBonus;
                case "builder":
                case "road_builder":
                    return (stew / 3) + (intel / 4) + (worker.Strong ? 2 : 0) + (worker.Wise ? 2 : 0) + lvlBonus;
                case "farmer":
                    return (stew / 3) + (worker.Peaceful ? 3 : 0) + (worker.Wise ? 1 : 0) + lvlBonus;
                case "hunter":
                    return (worker.EagleEyed ? 4 : 0) + (worker.Agile ? 3 : 0) + (war / 3) + lvlBonus;
                case "gatherer_herbs":
                case "gatherer_bushes":
                case "gatherer_honey":
                    return (intel / 3) + (worker.Agile ? 2 : 0) + (worker.EagleEyed ? 2 : 0) + (worker.Wise ? 2 : 0);
                case "manure_cleaner":
                case "cleaner":
                    return 1 + (worker.Peaceful ? 1 : 0);
                default:
                    return 0;
            }
        }

        // Returns the job ID of the open role with highest aptitude (breaking ties by
        // larger open count, then lower filled count, then stable ordinal ID).
        // Returns null when no role has a positive open slot or a clear aptitude > 0.
        public static string ChooseBestOpenRole(IReadOnlyList<OpenRole> roles, WorkerProfile worker)
        {
            if (roles == null || roles.Count == 0) return null;
            string bestId = null;
            int bestScore = 0;
            int bestOpen = 0;
            int bestFilled = int.MaxValue;

            for (int i = 0; i < roles.Count; i++)
            {
                var r = roles[i];
                if (string.IsNullOrEmpty(r.Id) || r.OpenSlots <= 0) continue;
                int score = ScoreRole(r.Id, worker);
                if (score <= 0) continue;
                bool better = score > bestScore
                    || (score == bestScore && r.OpenSlots > bestOpen)
                    || (score == bestScore && r.OpenSlots == bestOpen && r.FilledSlots < bestFilled)
                    || (score == bestScore && r.OpenSlots == bestOpen && r.FilledSlots == bestFilled
                        && bestId != null && string.CompareOrdinal(r.Id, bestId) < 0);
                if (better)
                {
                    bestId = r.Id;
                    bestScore = score;
                    bestOpen = r.OpenSlots;
                    bestFilled = r.FilledSlots;
                }
            }
            return bestId;
        }
    }
}

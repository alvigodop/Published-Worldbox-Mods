namespace DivineDynasties.CivilianEmployment
{
    public static class NativeVacancyPriority
    {
        // The first three indices are the qualified H65 roles. Farming and
        // sanitation also have their own work-backed native board slots.
        internal const int Woodcutting = 0, Mining = 1, DepositMining = 2, Farming = 3, Sanitation = 4;

        public readonly struct Staffing
        {
            public int Open { get; }
            internal int Filled { get; }

            internal Staffing(int open, int filled)
            {
                Open = open;
                Filled = filled;
            }

            public static Staffing FromBoard(int demand, int occupied)
            {
                int open = Vacancies(demand, occupied);
                return open == 0 ? default : new Staffing(open, occupied);
            }
        }

        public static int Preferred(int wood, int miner, int deposit) =>
            PreferredForOrdinaryJobs(wood, miner, deposit, 0, 0, false);

        public static int PreferredForOrdinaryJobs(int wood, int miner, int deposit, int farm, int sanitation,
            bool nativeMinerAptitude) =>
            PreferredByCoverage(new Staffing(wood, 0), new Staffing(miner, 0), new Staffing(deposit, 0),
                new Staffing(farm, 0), new Staffing(sanitation, 0), nativeMinerAptitude);

        public static int PreferredByCoverage(Staffing wood, Staffing miner, Staffing deposit,
            Staffing farm, Staffing sanitation, bool nativeMinerAptitude)
        {
            if (wood.Open < 0 || miner.Open < 0 || deposit.Open < 0 || farm.Open < 0 || sanitation.Open < 0)
                return -1;
            int pressure = 1, coverage = int.MaxValue, best = -1, leaders = 0;
            bool coverageTied = false;
            void Consider(Staffing role, int index)
            {
                if (role.Open > pressure)
                {
                    best = index;
                    pressure = role.Open;
                    coverage = role.Filled;
                    leaders = 1;
                    coverageTied = false;
                    return;
                }
                if (role.Open != pressure || leaders == 0) return;
                ++leaders;
                // When open counts are equal, lower occupancy also means
                // a smaller filled share of the native board's own demand.
                if (role.Filled < coverage)
                {
                    best = index;
                    coverage = role.Filled;
                    coverageTied = false;
                }
                else if (role.Filled == coverage)
                    coverageTied = true;
            }

            Consider(wood, Woodcutting);
            Consider(miner, Mining);
            Consider(deposit, DepositMining);
            Consider(farm, Farming);
            Consider(sanitation, Sanitation);
            // Preserve the proven native Miner bonus at tied deposit demand.
            if (leaders > 1 && nativeMinerAptitude && deposit.Open == pressure)
                return DepositMining;
            return coverageTied ? -1 : best;
        }

        public static bool IsDepositTopTie(int wood, int miner, int deposit) =>
            wood >= 0 && miner >= 0 && deposit >= 2 &&
            deposit >= wood && deposit >= miner && (deposit == wood || deposit == miner);

        public static int Vacancies(int demand, int occupied)
        {
            return demand > 0 && occupied >= 0 && occupied < demand ? demand-occupied : 0;
        }
    }
}

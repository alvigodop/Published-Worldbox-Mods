using Newtonsoft.Json.Linq;

namespace MetaRules.Game
{
    // Rank recorded for the character at death, not an office held in every group listed.
    internal static class ArchiveRank
    {
        internal enum Kind { Unknown, None, King, Leader, Captain }

        internal static Kind Read(JObject snapshot)
        {
            var rank = snapshot["Rank"];
            if (rank == null || rank.Type != JTokenType.String) return Kind.Unknown;
            switch ((string)rank)
            {
                case "none": return Kind.None;
                case "king": return Kind.King;
                case "leader": return Kind.Leader;
                case "captain": return Kind.Captain;
                default: return Kind.Unknown;
            }
        }

        internal static bool Leadership(Kind rank)
        {
            return rank == Kind.King || rank == Kind.Leader || rank == Kind.Captain;
        }

        internal static string Label(Kind rank)
        {
            switch (rank)
            {
                case Kind.King: return "archive_rank_king";
                case Kind.Leader: return "archive_rank_leader";
                case Kind.Captain: return "archive_rank_captain";
                case Kind.None: return "archive_rank_none";
                default: return "archive_rank_unknown";
            }
        }
    }
}

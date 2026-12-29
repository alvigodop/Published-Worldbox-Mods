using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DivineDynasties.CivilianResponse
{
    public static class CareerEducationObservation
    {
        public static bool TryReadActorEducation(Actor actor, out int booksRead, out int educationXpEarned)
        {
            booksRead = educationXpEarned = 0;
            if (actor == null || !CareerEducation.Enabled) return false;
            return CareerEducation.TrySnapshotActor(actor.getID(), out booksRead, out educationXpEarned);
        }
    }

    // Pure career education and reading progression policy + bounded native
    // postfix on BehFinishReading.execute. Awards bounded reading XP and natural
    // scholarly progression ("wise") without touching hereditary/bloodline traits.
    public static class CareerEducation
    {
        public const int MinBooksForWisdom = 3;
        public const int MinLevelForWisdom = 4;
        public const int MinIntelForWisdom = 6;
        public const int MaxReadingXp = 8;
        private const int MaxTrackedActors = 4096;

        internal static bool Enabled { get; private set; }

        private sealed class StudyRecord
        {
            internal int BooksRead;
            internal int EducationXp;
        }

        private static readonly Dictionary<long, StudyRecord> studyLog = new Dictionary<long, StudyRecord>();
        private static MapStats epoch;

        public static int ReadingXpReward(int intelligence, int level, bool canLevelUp)
        {
            if (!canLevelUp || intelligence < 0 || level < 0) return 0;
            int xp = 3 + Math.Min(3, intelligence / 4) + (level >= 5 ? 1 : 0);
            return Math.Max(1, Math.Min(MaxReadingXp, xp));
        }

        public static bool QualifiesForScholarlyTrait(
            int booksRead, int level, int intelligence,
            bool alreadyWise, bool hasStupidTrait)
        {
            if (alreadyWise || hasStupidTrait) return false;
            return booksRead >= MinBooksForWisdom &&
                   level >= MinLevelForWisdom &&
                   intelligence >= MinIntelForWisdom;
        }

        internal static bool TrySnapshotActor(long actorId, out int booksRead, out int xp)
        {
            if (!ReferenceEquals(World.world?.map_stats, epoch) || !studyLog.TryGetValue(actorId, out var rec))
            {
                booksRead = xp = 0;
                return false;
            }
            booksRead = rec.BooksRead;
            xp = rec.EducationXp;
            return true;
        }

        internal static bool Bind(Harmony harmony)
        {
            var target = AccessTools.DeclaredMethod(typeof(BehFinishReading), "execute", new[] { typeof(Actor) });
            if (target == null || target.IsStatic) return false;
            Enabled = true;
            harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(CareerEducation), nameof(BeforeRead)) { priority = Priority.Last },
                postfix: new HarmonyMethod(typeof(CareerEducation), nameof(AfterRead)) { priority = Priority.Last });
            return true;
        }

        private static void BeforeRead(Actor __0, out Book __state)
        {
            __state = __0 != null && __0.isAlive() && __0.beh_book_target != null && __0.beh_book_target.isAlive()
                ? __0.beh_book_target : null;
        }

        private static void AfterRead(Actor __0, bool __runOriginal, Book __state)
        {
            if (!Enabled || !__runOriginal || __state == null || __0 == null || !__0.isAlive() || !__0.isAdult() ||
                !__0.isKingdomCiv() || __0.data == null)
                return;
            try
            {
                var cur = World.world?.map_stats;
                if (!ReferenceEquals(cur, epoch))
                {
                    epoch = cur;
                    studyLog.Clear();
                }
                long id = __0.getID();
                if (id <= 0) return;
                if (!studyLog.TryGetValue(id, out var rec))
                {
                    if (studyLog.Count >= MaxTrackedActors) studyLog.Clear();
                    rec = new StudyRecord();
                    studyLog[id] = rec;
                }
                rec.BooksRead++;

                int xp = ReadingXpReward(__0.intelligence, __0.level, __0.asset?.can_level_up == true);
                if (xp > 0)
                {
                    __0.addExperience(xp);
                    rec.EducationXp += xp;
                }

                if (QualifiesForScholarlyTrait(rec.BooksRead, __0.level, __0.intelligence,
                    __0.hasTrait("wise"), __0.hasTrait("stupid")))
                {
                    __0.addTrait("wise");
                }
            }
            catch (Exception) { }
        }
    }
}

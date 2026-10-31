using System;
using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Data;

namespace AuscultaVR.Quiz
{
    /// <summary>The clips of a round, plus anything that stopped it reaching the requested size.</summary>
    public sealed class QuizPlan
    {
        public List<ClipEntry> Clips = new List<ClipEntry>();
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Draws the clips of a round from a pool: labels balanced if asked, positions spread, each
    /// subject used once where the pool allows, order shuffled. The same seed gives the same round.
    /// It never fills a label's share with another label, so a short pool gives a shorter round.
    /// </summary>
    public static class QuizBuilder
    {
        /// <summary>The seed a round should use: the fixed one, or a fresh one to record in the log.</summary>
        public static int ResolveSeed(ClipSelectionSettings selection)
        {
            return selection.useFixedSeed ? selection.seed : Environment.TickCount;
        }

        public static QuizPlan Build(IEnumerable<ClipEntry> pool, QuizSettings quiz, ClipSelectionSettings selection)
        {
            return Build(pool, quiz, ResolveSeed(selection));
        }

        public static QuizPlan Build(IEnumerable<ClipEntry> pool, QuizSettings quiz, int seed)
        {
            var rng = new Random(seed);
            var plan = new QuizPlan();
            var usedSubjects = new HashSet<string>();
            var positionUse = new Dictionary<string, int>();
            var candidates = Shuffled(pool, rng);

            if (quiz.balanceByLabel)
            {
                var labels = Shuffled((ClipLabel[])Enum.GetValues(typeof(ClipLabel)), rng);
                int share = quiz.questionCount / labels.Count;
                int extra = quiz.questionCount % labels.Count;
                for (int i = 0; i < labels.Count; i++)
                {
                    int wanted = share + (i < extra ? 1 : 0);
                    var ofLabel = candidates.Where(c => c.Label == labels[i]).ToList();
                    int found = Draw(ofLabel, wanted, plan.Clips, usedSubjects, positionUse);
                    if (found < wanted)
                        plan.Warnings.Add($"only {found} of {wanted} '{ClipLabels.ToId(labels[i])}' clips available");
                }
            }
            else
            {
                int found = Draw(candidates, quiz.questionCount, plan.Clips, usedSubjects, positionUse);
                if (found < quiz.questionCount)
                    plan.Warnings.Add($"only {found} of {quiz.questionCount} clips available");
            }

            plan.Clips = Shuffled(plan.Clips, rng);
            return plan;
        }

        static int Draw(List<ClipEntry> candidates, int wanted, List<ClipEntry> picked,
            HashSet<string> usedSubjects, Dictionary<string, int> positionUse)
        {
            int found = 0;
            while (found < wanted && candidates.Count > 0)
            {
                // New subjects first, then the least used position; shuffled order breaks ties.
                var clip = candidates
                    .OrderBy(c => usedSubjects.Contains(c.SubjectId) ? 1 : 0)
                    .ThenBy(c => Uses(positionUse, c.PositionId))
                    .First();
                candidates.Remove(clip);
                picked.Add(clip);
                usedSubjects.Add(clip.SubjectId);
                positionUse[clip.PositionId] = Uses(positionUse, clip.PositionId) + 1;
                found++;
            }
            return found;
        }

        static int Uses(Dictionary<string, int> positionUse, string positionId)
        {
            return positionUse.TryGetValue(positionId, out int uses) ? uses : 0;
        }

        static List<T> Shuffled<T>(IEnumerable<T> items, Random rng)
        {
            var list = items.ToList();
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }
    }
}

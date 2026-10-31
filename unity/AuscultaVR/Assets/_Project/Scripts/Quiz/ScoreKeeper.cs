using AuscultaVR.Data;

namespace AuscultaVR.Quiz
{
    /// <summary>Counts answers overall and per ground-truth label.</summary>
    public sealed class ScoreKeeper
    {
        readonly int[] asked = new int[4];
        readonly int[] right = new int[4];

        public int Total { get; private set; }
        public int Correct { get; private set; }

        public int TotalFor(ClipLabel label) => asked[(int)label];
        public int CorrectFor(ClipLabel label) => right[(int)label];

        /// <summary>Records one answer. Returns true if it was correct.</summary>
        public bool Record(ClipLabel truth, ClipLabel chosen)
        {
            bool correct = truth == chosen;
            Total++;
            asked[(int)truth]++;
            if (correct)
            {
                Correct++;
                right[(int)truth]++;
            }
            return correct;
        }
    }
}

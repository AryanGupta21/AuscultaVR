using System.Collections.Generic;
using AuscultaVR.Data;

namespace AuscultaVR.Quiz
{
    public enum QuizState
    {
        Listening,
        Answered,
        Finished,
    }

    /// <summary>
    /// Progress through one round. Plain C#: it holds the rules and ignores anything out of order,
    /// so a repeated click cannot change the score. A play counts when it starts, so lifting the
    /// stethoscope early still uses it. Answering is open at once; listening is not required.
    /// </summary>
    public sealed class QuizRound
    {
        readonly IReadOnlyList<ClipEntry> clips;

        public QuizRound(IReadOnlyList<ClipEntry> clips, int maxPlays)
        {
            this.clips = clips;
            MaxPlays = maxPlays;
            State = clips.Count > 0 ? QuizState.Listening : QuizState.Finished;
        }

        public QuizState State { get; private set; }
        public ScoreKeeper Score { get; } = new ScoreKeeper();
        public int Index { get; private set; }
        public int Count => clips.Count;
        public int MaxPlays { get; }
        public int PlaysUsed { get; private set; }

        /// <summary>The clip of the current question, or null when finished.</summary>
        public ClipEntry Current => Index < clips.Count ? clips[Index] : null;

        public ClipLabel? LastChosen { get; private set; }
        public bool LastCorrect { get; private set; }

        public bool CanPlay => State == QuizState.Listening && PlaysUsed < MaxPlays;
        public bool CanAnswer => State == QuizState.Listening;

        public void RegisterPlayStarted()
        {
            if (State == QuizState.Listening && PlaysUsed < MaxPlays)
                PlaysUsed++;
        }

        /// <summary>Submits an answer. Returns false if an answer is not accepted now.</summary>
        public bool Submit(ClipLabel chosen)
        {
            if (!CanAnswer) return false;
            LastChosen = chosen;
            LastCorrect = Score.Record(Current.Label, chosen);
            State = QuizState.Answered;
            return true;
        }

        /// <summary>Moves on after an answer. Returns false if the current question is unanswered.</summary>
        public bool Next()
        {
            if (State != QuizState.Answered) return false;
            Index++;
            PlaysUsed = 0;
            LastChosen = null;
            State = Index < clips.Count ? QuizState.Listening : QuizState.Finished;
            return true;
        }
    }
}

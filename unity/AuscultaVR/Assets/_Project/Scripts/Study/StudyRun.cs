using System;
using AuscultaVR.Data;

namespace AuscultaVR.Study
{
    /// <summary>Which test set comes first. The post-test always uses the other set.</summary>
    public enum TestOrder
    {
        AThenB,
        BThenA,
    }

    /// <summary>The parts of a study run, in the only order they can be taken.</summary>
    public enum StageKind
    {
        PreTest,
        Training,
        PostTest,
    }

    /// <summary>The six study sessions a run can use.</summary>
    public enum SessionSlot
    {
        PreTestA,
        PreTestB,
        PostTestA,
        PostTestB,
        Training3D,
        TrainingAudioOnly,
    }

    /// <summary>What a finished stage produced. Scores come from the quiz's own score keeper.</summary>
    public sealed class StageResult
    {
        public StageKind Stage;
        public string ConfigId = "";
        public int Correct;
        public int Total;
        /// <summary>Per label, indexed by <see cref="ClipLabel"/>; empty when restored from a run file.</summary>
        public int[] CorrectByLabel = new int[0];
        public int[] TotalByLabel = new int[0];
        /// <summary>The session file's name, empty for a demo run.</summary>
        public string SessionFile = "";
        public bool SaveFailed;
    }

    /// <summary>
    /// One participant's pass through Pre-test → Training → Post-test. Pure C#: it decides what may
    /// happen next and holds the results, and knows nothing about scenes or files. A stage can only
    /// start when it is the next one, so none can be skipped or taken twice.
    /// </summary>
    public sealed class StudyRun
    {
        public static readonly StageKind[] Stages = { StageKind.PreTest, StageKind.Training, StageKind.PostTest };

        readonly StageResult[] results = new StageResult[Stages.Length];

        public StudyRun(string runId, string participantCode, StudyCondition condition, TestOrder order)
        {
            RunId = runId ?? "";
            ParticipantCode = participantCode ?? "";
            Condition = condition;
            Order = order;
        }

        public string RunId { get; }
        public string ParticipantCode { get; }
        public StudyCondition Condition { get; }
        public TestOrder Order { get; }

        /// <summary>A blank code is a demo run: it works the same way and saves nothing.</summary>
        public bool Saving => !string.IsNullOrEmpty(ParticipantCode);

        /// <summary>Index of the next stage to take; equals the stage count when all are done.</summary>
        public int StageIndex { get; private set; }

        public bool IsComplete => StageIndex >= Stages.Length;

        /// <summary>True while a stage's session is running.</summary>
        public bool StageInProgress { get; private set; }

        /// <summary>True after the researcher ended the run early. A resume clears it.</summary>
        public bool Ended { get; private set; }

        /// <summary>The next stage, or null when the run is complete.</summary>
        public StageKind? NextStage => IsComplete ? (StageKind?)null : Stages[StageIndex];

        /// <summary>How often the next stage has already been started and stopped; above zero means a restart.</summary>
        public int PreviousStarts { get; private set; }

        public StageResult ResultFor(StageKind stage) => results[(int)stage];

        /// <summary>Starts <paramref name="stage"/> if it is the next one and nothing is running.</summary>
        public bool TryStartStage(StageKind stage)
        {
            if (Ended || IsComplete || StageInProgress || stage != Stages[StageIndex]) return false;
            StageInProgress = true;
            return true;
        }

        /// <summary>Records the running stage as complete and moves on. Returns false if it was not running.</summary>
        public bool CompleteStage(StageResult result)
        {
            if (!StageInProgress || result == null || result.Stage != Stages[StageIndex]) return false;
            results[StageIndex] = result;
            StageInProgress = false;
            StageIndex++;
            PreviousStarts = 0;
            return true;
        }

        /// <summary>The running stage stopped without finishing; it will be taken again from the start.</summary>
        public void StopStage()
        {
            if (!StageInProgress) return;
            StageInProgress = false;
            PreviousStarts++;
        }

        /// <summary>Ends the run early; any running stage is stopped.</summary>
        public void End()
        {
            StopStage();
            Ended = true;
        }

        /// <summary>Continues an ended or interrupted run at its next stage.</summary>
        public void Resume() => Ended = false;

        /// <summary>Rebuilds a run from completed stages read back from its run file.</summary>
        public static StudyRun Restore(string runId, string participantCode, StudyCondition condition, TestOrder order,
            StageResult[] completed, int previousStarts)
        {
            var run = new StudyRun(runId, participantCode, condition, order);
            foreach (var result in completed ?? Array.Empty<StageResult>())
            {
                if (run.IsComplete || result == null || result.Stage != Stages[run.StageIndex])
                    throw new ArgumentException("Completed stages must be in run order.");
                run.results[run.StageIndex++] = result;
            }
            run.PreviousStarts = Math.Max(0, previousStarts);
            return run;
        }

        /// <summary>The session a stage uses for a condition and test order.</summary>
        public static SessionSlot SlotFor(StageKind stage, StudyCondition condition, TestOrder order)
        {
            bool aFirst = order == TestOrder.AThenB;
            switch (stage)
            {
                case StageKind.PreTest: return aFirst ? SessionSlot.PreTestA : SessionSlot.PreTestB;
                case StageKind.PostTest: return aFirst ? SessionSlot.PostTestB : SessionSlot.PostTestA;
                default: return condition == StudyCondition.Positioned3D ? SessionSlot.Training3D : SessionSlot.TrainingAudioOnly;
            }
        }

        /// <summary>True when the stage runs in the 3D trainer; every other stage is audio-only.</summary>
        public static bool UsesTrainerScene(StageKind stage, StudyCondition condition)
        {
            return stage == StageKind.Training && condition == StudyCondition.Positioned3D;
        }
    }
}

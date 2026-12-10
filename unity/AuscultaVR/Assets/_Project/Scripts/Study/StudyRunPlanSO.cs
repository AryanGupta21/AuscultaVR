using System.Collections.Generic;
using AuscultaVR.Data;
using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>
    /// The six sessions a study run draws on. <see cref="StudyRun.SlotFor"/> decides which one a
    /// stage uses; this asset only supplies them, and <see cref="Validate"/> checks each has the
    /// condition and type its slot needs.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Study Run Plan", fileName = "StudyRunPlan")]
    public sealed class StudyRunPlanSO : ScriptableObject
    {
        [SerializeField] SessionConfig preTestA;
        [SerializeField] SessionConfig preTestB;
        [SerializeField] SessionConfig postTestA;
        [SerializeField] SessionConfig postTestB;
        [SerializeField] SessionConfig training3D;
        [SerializeField] SessionConfig trainingAudioOnly;

        public SessionConfig Get(SessionSlot slot)
        {
            switch (slot)
            {
                case SessionSlot.PreTestA: return preTestA;
                case SessionSlot.PreTestB: return preTestB;
                case SessionSlot.PostTestA: return postTestA;
                case SessionSlot.PostTestB: return postTestB;
                case SessionSlot.Training3D: return training3D;
                default: return trainingAudioOnly;
            }
        }

        public SessionConfig For(StageKind stage, StudyCondition condition, TestOrder order) =>
            Get(StudyRun.SlotFor(stage, condition, order));

        /// <summary>Problems with the assigned sessions; empty when the plan is usable.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            Check(SessionSlot.PreTestA, StudyCondition.AudioOnly, SessionType.PreTest, problems);
            Check(SessionSlot.PreTestB, StudyCondition.AudioOnly, SessionType.PreTest, problems);
            Check(SessionSlot.PostTestA, StudyCondition.AudioOnly, SessionType.PostTest, problems);
            Check(SessionSlot.PostTestB, StudyCondition.AudioOnly, SessionType.PostTest, problems);
            Check(SessionSlot.Training3D, StudyCondition.Positioned3D, SessionType.Training, problems);
            Check(SessionSlot.TrainingAudioOnly, StudyCondition.AudioOnly, SessionType.Training, problems);
            if (preTestA != null && postTestA != null && preTestA.Pool != postTestA.Pool)
                problems.Add("Pre-test A and post-test A must use the same clip group.");
            if (preTestB != null && postTestB != null && preTestB.Pool != postTestB.Pool)
                problems.Add("Pre-test B and post-test B must use the same clip group.");
            if (training3D != null && trainingAudioOnly != null && training3D.Pool != trainingAudioOnly.Pool)
                problems.Add("Both training sessions must use the same clip group.");
            return problems;
        }

        void Check(SessionSlot slot, StudyCondition condition, SessionType type, List<string> problems)
        {
            var config = Get(slot);
            if (config == null) problems.Add($"{slot}: no session assigned.");
            else if (config.Condition != condition || config.SessionType != type)
                problems.Add($"{slot}: '{config.ConfigId}' is {config.Condition} {config.SessionType}, expected {condition} {type}.");
        }

        internal void Configure(SessionConfig preA, SessionConfig preB, SessionConfig postA, SessionConfig postB,
            SessionConfig train3D, SessionConfig trainFlat)
        {
            preTestA = preA;
            preTestB = preB;
            postTestA = postA;
            postTestB = postB;
            training3D = train3D;
            trainingAudioOnly = trainFlat;
        }
    }
}

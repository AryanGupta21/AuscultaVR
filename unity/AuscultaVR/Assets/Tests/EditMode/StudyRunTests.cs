using System;
using System.IO;
using System.Linq;
using AuscultaVR.Data;
using AuscultaVR.Study;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Tests
{
    /// <summary>Phase 6: the run's stage rules, the run file and the study run plan asset.</summary>
    public class StudyRunTests
    {
        string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "AuscultaVRRunTest", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        static StudyRun NewRun(string code = "P123") =>
            new StudyRun("P123-run-20261130T100000Z", code, StudyCondition.AudioOnly, TestOrder.AThenB);

        static StageResult Done(StageKind stage, int correct = 3, int total = 4) =>
            new StageResult { Stage = stage, ConfigId = "cfg-" + stage, Correct = correct, Total = total, SessionFile = stage + ".csv" };

        // ---------- Stage order ----------

        [Test]
        public void StagesRunOnlyInOrder()
        {
            var run = NewRun();
            Assert.AreEqual(StageKind.PreTest, run.NextStage);
            Assert.IsFalse(run.TryStartStage(StageKind.Training), "training cannot come before the pre-test");
            Assert.IsFalse(run.TryStartStage(StageKind.PostTest));
            Assert.IsTrue(run.TryStartStage(StageKind.PreTest));
            Assert.IsFalse(run.TryStartStage(StageKind.PreTest), "a running stage cannot start twice");
            Assert.IsFalse(run.CompleteStage(Done(StageKind.Training)), "only the running stage can complete");
            Assert.IsTrue(run.CompleteStage(Done(StageKind.PreTest)));
            Assert.IsFalse(run.TryStartStage(StageKind.PreTest), "a finished stage cannot be retaken");
            Assert.AreEqual(StageKind.Training, run.NextStage);

            Assert.IsTrue(run.TryStartStage(StageKind.Training));
            Assert.IsTrue(run.CompleteStage(Done(StageKind.Training)));
            Assert.IsTrue(run.TryStartStage(StageKind.PostTest));
            Assert.IsTrue(run.CompleteStage(Done(StageKind.PostTest)));
            Assert.IsTrue(run.IsComplete);
            Assert.IsNull(run.NextStage);
            Assert.IsFalse(run.TryStartStage(StageKind.PostTest));
        }

        [Test]
        public void CompletingWithoutStartingIsRejected()
        {
            var run = NewRun();
            Assert.IsFalse(run.CompleteStage(Done(StageKind.PreTest)));
            Assert.AreEqual(0, run.StageIndex);
        }

        [Test]
        public void StoppedStageIsTakenAgainAndCounted()
        {
            var run = NewRun();
            run.TryStartStage(StageKind.PreTest);
            run.StopStage();
            Assert.AreEqual(1, run.PreviousStarts);
            Assert.AreEqual(StageKind.PreTest, run.NextStage);
            Assert.IsTrue(run.TryStartStage(StageKind.PreTest));
            run.CompleteStage(Done(StageKind.PreTest));
            Assert.AreEqual(0, run.PreviousStarts, "the count belongs to the stage that was stopped");
        }

        [Test]
        public void EndedRunStartsNothingUntilResumed()
        {
            var run = NewRun();
            run.TryStartStage(StageKind.PreTest);
            run.End();
            Assert.IsTrue(run.Ended);
            Assert.IsFalse(run.StageInProgress);
            Assert.IsFalse(run.TryStartStage(StageKind.PreTest));
            run.Resume();
            Assert.IsTrue(run.TryStartStage(StageKind.PreTest));
        }

        [Test]
        public void BlankCodeIsADemoRun()
        {
            Assert.IsFalse(NewRun("").Saving);
            Assert.IsTrue(NewRun("P001").Saving);
        }

        [Test]
        public void RestoreKeepsCompletedStagesAndRejectsGaps()
        {
            var run = StudyRun.Restore("r", "P123", StudyCondition.Positioned3D, TestOrder.BThenA,
                new[] { Done(StageKind.PreTest, 5, 12) }, 1);
            Assert.AreEqual(StageKind.Training, run.NextStage);
            Assert.AreEqual(5, run.ResultFor(StageKind.PreTest).Correct);
            Assert.AreEqual(1, run.PreviousStarts);
            Assert.Throws<ArgumentException>(() => StudyRun.Restore("r", "P123", StudyCondition.AudioOnly, TestOrder.AThenB,
                new[] { Done(StageKind.Training) }, 0));
        }

        // ---------- Which session and scene ----------

        [TestCase(StudyCondition.Positioned3D, TestOrder.AThenB, SessionSlot.PreTestA, SessionSlot.Training3D, SessionSlot.PostTestB)]
        [TestCase(StudyCondition.Positioned3D, TestOrder.BThenA, SessionSlot.PreTestB, SessionSlot.Training3D, SessionSlot.PostTestA)]
        [TestCase(StudyCondition.AudioOnly, TestOrder.AThenB, SessionSlot.PreTestA, SessionSlot.TrainingAudioOnly, SessionSlot.PostTestB)]
        [TestCase(StudyCondition.AudioOnly, TestOrder.BThenA, SessionSlot.PreTestB, SessionSlot.TrainingAudioOnly, SessionSlot.PostTestA)]
        public void EachConditionAndOrderUsesTheRightSessions(StudyCondition condition, TestOrder order,
            SessionSlot pre, SessionSlot training, SessionSlot post)
        {
            Assert.AreEqual(pre, StudyRun.SlotFor(StageKind.PreTest, condition, order));
            Assert.AreEqual(training, StudyRun.SlotFor(StageKind.Training, condition, order));
            Assert.AreEqual(post, StudyRun.SlotFor(StageKind.PostTest, condition, order));
        }

        [Test]
        public void OnlyThreeDTrainingUsesTheTrainerScene()
        {
            foreach (StageKind stage in Enum.GetValues(typeof(StageKind)))
            {
                Assert.AreEqual(stage == StageKind.Training, StudyRun.UsesTrainerScene(stage, StudyCondition.Positioned3D));
                Assert.IsFalse(StudyRun.UsesTrainerScene(stage, StudyCondition.AudioOnly));
            }
        }

        [Test]
        public void PlanAssetMatchesItsSlots()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(StudyRunPlanSO));
            Assert.AreEqual(1, guids.Length, "expected exactly one StudyRunPlan asset");
            var plan = AssetDatabase.LoadAssetAtPath<StudyRunPlanSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
            CollectionAssert.IsEmpty(plan.Validate());
            Assert.AreEqual("pretest-a-v1", plan.Get(SessionSlot.PreTestA).ConfigId);
            Assert.AreEqual("pretest-b-v1", plan.Get(SessionSlot.PreTestB).ConfigId);
            Assert.AreEqual("posttest-a-v1", plan.Get(SessionSlot.PostTestA).ConfigId);
            Assert.AreEqual("posttest-b-v1", plan.Get(SessionSlot.PostTestB).ConfigId);
            Assert.AreEqual("training-positioned3d-v1", plan.Get(SessionSlot.Training3D).ConfigId);
            Assert.AreEqual("training-audioonly-v1", plan.Get(SessionSlot.TrainingAudioOnly).ConfigId);
        }

        [Test]
        public void PlanReportsAWrongSession()
        {
            var good = AssetDatabase.LoadAssetAtPath<SessionConfig>("Assets/_Project/ScriptableObjects/SessionConfigs/PreTest_A.asset");
            var plan = ScriptableObject.CreateInstance<StudyRunPlanSO>();
            try
            {
                plan.Configure(good, good, good, good, good, good);
                var problems = plan.Validate();
                Assert.IsTrue(problems.Any(p => p.StartsWith("PostTestA")), string.Join("; ", problems));
                Assert.IsTrue(problems.Any(p => p.StartsWith("Training3D")));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(plan);
            }
        }

        // ---------- Run file ----------

        [Test]
        public void RunFileRoundTrips()
        {
            var run = NewRun();
            var log = new RunLog(directory, run, "1.0");
            log.RunStarted();
            log.StageStarted(StageKind.PreTest, "cfg-PreTest", false);
            log.Paused(StageKind.PreTest, 1500);
            log.StageEnded(StageKind.PreTest, "cfg-PreTest", "complete", Done(StageKind.PreTest, 7, 12));
            log.StageStarted(StageKind.Training, "cfg-Training", false);
            log.StageEnded(StageKind.Training, "cfg-Training", "cancelled", Done(StageKind.Training, 1, 2));
            log.RunEnded("ended");
            Assert.IsFalse(log.Failed);

            var summary = RunLog.Read(log.FilePath);
            Assert.IsNotNull(summary);
            Assert.AreEqual(run.RunId, summary.RunId);
            Assert.AreEqual("P123", summary.ParticipantCode);
            Assert.AreEqual(StudyCondition.AudioOnly, summary.Condition);
            Assert.AreEqual(TestOrder.AThenB, summary.Order);
            Assert.AreEqual(1, summary.Completed.Count);
            Assert.AreEqual(7, summary.Completed[0].Correct);
            Assert.AreEqual(12, summary.Completed[0].Total);
            Assert.AreEqual("PreTest.csv", summary.Completed[0].SessionFile);
            Assert.AreEqual(1, summary.PreviousStarts, "training was started once");
            Assert.IsNull(summary.OpenStage);
            Assert.AreEqual("ended", summary.EndStatus);
            Assert.IsFalse(summary.IsComplete);

            var lines = File.ReadAllLines(log.FilePath);
            Assert.AreEqual(string.Join(",", RunLog.Columns), lines[0]);
            var cancelled = CsvReader.Split(lines.Single(l => l.Contains(",cancelled,")));
            Assert.AreEqual("", cancelled[Array.IndexOf(RunLog.Columns, "correct")], "a stopped stage has no score");
        }

        [Test]
        public void ResumeClearsTheEndAndOpenStageIsReported()
        {
            var run = NewRun();
            var log = new RunLog(directory, run, "1.0");
            log.RunStarted();
            log.RunEnded("ended");
            log.RunResumed();
            log.StageStarted(StageKind.PreTest, "cfg", false);
            var summary = RunLog.Read(log.FilePath);
            Assert.AreEqual("", summary.EndStatus);
            Assert.AreEqual(StageKind.PreTest, summary.OpenStage);
        }

        [Test]
        public void LatestPicksTheNewestRunOfThatCode()
        {
            var older = new StudyRun(RunLog.NewRunId("P123", new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc)), "P123", StudyCondition.AudioOnly, TestOrder.AThenB);
            var newer = new StudyRun(RunLog.NewRunId("P123", new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc)), "P123", StudyCondition.Positioned3D, TestOrder.BThenA);
            var other = new StudyRun(RunLog.NewRunId("P124", new DateTime(2026, 11, 3, 9, 0, 0, DateTimeKind.Utc)), "P124", StudyCondition.AudioOnly, TestOrder.AThenB);
            foreach (var r in new[] { older, newer, other })
                new RunLog(directory, r, "1.0").RunStarted();

            var latest = RunLog.Latest(directory, "P123");
            Assert.AreEqual(newer.RunId, latest.RunId);
            Assert.AreEqual(StudyCondition.Positioned3D, latest.Condition);
            Assert.IsNull(RunLog.Latest(directory, "P999"));
            Assert.IsNull(RunLog.Latest(Path.Combine(directory, "missing"), "P123"));
        }

        [Test]
        public void ReadRejectsOtherFiles()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "P123-run-x.csv");
            File.WriteAllText(path, "record,participant_code\nanswer,P123\n");
            Assert.IsNull(RunLog.Read(path));
        }

        [Test]
        public void CsvReaderUndoesCsvWriter()
        {
            var values = new[] { "plain", "with,comma", "with \"quotes\"", "", "end" };
            CollectionAssert.AreEqual(values, CsvReader.Split(CsvWriter.Row(values)));
        }

        // ---------- Level-check tone ----------

        [Test]
        public void ToneMatchesTheClipLoudnessTarget()
        {
            var samples = LevelCheckTone.Samples();
            int fade = (int)(LevelCheckTone.SampleRate * 0.03f);
            double sum = 0;
            for (int i = fade; i < samples.Length - fade; i++) sum += samples[i] * samples[i];
            double rms = Math.Sqrt(sum / (samples.Length - 2 * fade));
            Assert.AreEqual(LevelCheckTone.RmsDbfs, 20 * Math.Log10(rms), 0.1);
            Assert.Less(samples.Max(s => Mathf.Abs(s)), 1f);
            Assert.AreEqual(0f, samples[0], 1e-6f, "starts silent, so no click");
        }
    }
}

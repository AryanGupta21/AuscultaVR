using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Quiz;
using AuscultaVR.Study;
using AuscultaVR.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AuscultaVR.Tests
{
    /// <summary>
    /// Phase 6: whole study runs through the real Menu, Trainer and audio-only scenes, answered by
    /// script. Files go to a temporary folder and are compared with what the results screen shows.
    /// </summary>
    public class StudyRunFlowTests
    {
        const float TimeoutSeconds = 20f;

        StudyRunSO runState;
        SceneCatalogSO catalog;
        string root;
        string keep;
        List<Pointer> realPointers;

        static T LoadSingleAsset<T>() where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            var guids = UnityEditor.AssetDatabase.FindAssets("t:" + typeof(T).Name);
            Assert.AreEqual(1, guids.Length, $"expected exactly one {typeof(T).Name} asset");
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
#else
            Assert.Ignore("needs the Editor asset database");
            return null;
#endif
        }

        [SetUp]
        public void SetUp()
        {
            // A real cursor resting over the patient would move the stethoscope.
            realPointers = InputSystem.devices.OfType<Pointer>().ToList();
            foreach (var pointer in realPointers) InputSystem.RemoveDevice(pointer);
            runState = LoadSingleAsset<StudyRunSO>();
            catalog = LoadSingleAsset<SceneCatalogSO>();
            runState.Clear();
            // Set AUSCULTAVR_KEEP_RUN_FILES to a folder to keep each test's files for tools/validate_sessions.py.
            keep = Environment.GetEnvironmentVariable("AUSCULTAVR_KEEP_RUN_FILES");
            root = string.IsNullOrEmpty(keep)
                ? Path.Combine(Path.GetTempPath(), "AuscultaVRRunFlow", Guid.NewGuid().ToString("N"))
                : Path.Combine(keep, TestContext.CurrentContext.Test.MethodName);
            runState.DataRoot = root;
        }

        [TearDown]
        public void TearDown()
        {
            runState.Clear();
            runState.DataRoot = null;
            AudioListener.pause = false;
            foreach (var pointer in realPointers) InputSystem.AddDevice(pointer);
            if (string.IsNullOrEmpty(keep) && Directory.Exists(root)) Directory.Delete(root, true);
        }

        // ---------- Helpers ----------

        IEnumerator WaitFor(Func<bool> condition, string what)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - start > TimeoutSeconds) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        static StudyMenuController Menu() => UnityEngine.Object.FindAnyObjectByType<StudyMenuController>();
        static QuizController Quiz() => UnityEngine.Object.FindAnyObjectByType<QuizController>();

        IEnumerator OpenMenu()
        {
            SceneManager.LoadScene(catalog.MenuScene, LoadSceneMode.Single);
            yield return WaitFor(() => SceneManager.GetActiveScene().name == catalog.MenuScene && Menu() != null, "the menu");
            yield return null;
        }

        IEnumerator BackAtMenu(StudyMenuController.MenuScreen screen)
        {
            yield return WaitFor(() => SceneManager.GetActiveScene().name == catalog.MenuScene && Menu() != null, "the menu");
            yield return null;
            Assert.AreEqual(screen, Menu().Current, Menu().Body);
        }

        IEnumerator BeginAndWaitForQuiz(string expectedScene)
        {
            Menu().BeginStage();
            yield return WaitFor(() => SceneManager.GetActiveScene().name == expectedScene && Quiz() != null && Quiz().IsRunning,
                "a session in " + expectedScene);
        }

        /// <summary>Answers questions with <paramref name="label"/>. Answering all of them ends the session, which returns to the menu.</summary>
        static void AnswerAll(QuizController quiz, ClipLabel label, int limit = int.MaxValue)
        {
            for (int i = 0; i < limit && quiz.IsRunning; i++)
            {
                quiz.ChooseAnswer(label);
                quiz.Submit();
                if (i + 1 < limit) quiz.Next();
            }
        }

        void SetUpRun(string code, StudyCondition condition, TestOrder order)
        {
            var menu = Menu();
            menu.ShowSetup();
            menu.CodeField.text = code;
            menu.Choose(condition);
            menu.Choose(order);
        }

        static List<string[]> Rows(string path) =>
            File.ReadAllLines(path).Skip(1).Where(l => l.Length > 0).Select(l => CsvReader.Split(l).ToArray()).ToList();

        static int Col(string name) => Array.IndexOf(SessionLogger.Columns, name);
        static int RunCol(string name) => Array.IndexOf(RunLog.Columns, name);

        // ---------- Tests ----------

        [UnityTest]
        public IEnumerator SavedAudioOnlyRunLinksItsFilesAndScores()
        {
            yield return SavedRun("P990", StudyCondition.AudioOnly, TestOrder.BThenA,
                new[] { "pretest-b-v1", "training-audioonly-v1", "posttest-a-v1" });
        }

        [UnityTest]
        public IEnumerator SavedThreeDRunLinksItsFilesAndScores()
        {
            yield return SavedRun("P993", StudyCondition.Positioned3D, TestOrder.AThenB,
                new[] { "pretest-a-v1", "training-positioned3d-v1", "posttest-b-v1" });
        }

        IEnumerator SavedRun(string code, StudyCondition condition, TestOrder order, string[] configs)
        {
            yield return OpenMenu();
            SetUpRun(code, condition, order);
            Assert.IsTrue(Menu().StartRun());
            StringAssert.StartsWith("Part 1 of 3", Menu().Title);

            var labels = new[] { ClipLabel.Normal, ClipLabel.Crackle, ClipLabel.Wheeze };
            for (int stage = 0; stage < 3; stage++)
            {
                bool trainer = StudyRun.UsesTrainerScene(StudyRun.Stages[stage], condition);
                yield return BeginAndWaitForQuiz(trainer ? catalog.TrainerScene : catalog.AudioOnlyScene);
                Assert.IsFalse(Quiz().Panel.CancelButton.gameObject.activeSelf, "no cancel button during a run");
                AnswerAll(Quiz(), labels[stage]);
                yield return BackAtMenu(stage < 2 ? StudyMenuController.MenuScreen.Intro : StudyMenuController.MenuScreen.Results);
            }

            var run = runState.Current;
            Assert.IsTrue(run.IsComplete);
            var summary = RunLog.Latest(runState.RunDirectory, code);
            Assert.IsNotNull(summary);
            Assert.IsTrue(summary.IsComplete);
            CollectionAssert.AreEqual(configs, summary.Completed.Select(c => c.ConfigId).ToArray());

            foreach (var stage in summary.Completed)
            {
                string path = Path.Combine(runState.SessionDirectory, stage.SessionFile);
                Assert.IsTrue(File.Exists(path), "session file " + stage.SessionFile);
                var rows = Rows(path);
                var answers = rows.Where(r => r[0] == "answer").ToList();
                Assert.AreEqual("complete", rows.Last()[Col("status")]);
                Assert.AreEqual(stage.Total, answers.Count);
                Assert.AreEqual(stage.Correct, answers.Count(r => r[Col("correct")] == "true"), "run file and session file agree");
                Assert.IsTrue(answers.All(r => r[Col("participant_code")] == code));
                bool positioned = StudyRun.UsesTrainerScene(stage.Stage, condition);
                Assert.IsTrue(answers.All(r => (r[Col("position_id")] != "") == positioned), "only 3D training logs positions");
                Assert.AreEqual(stage.Correct, run.ResultFor(stage.Stage).Correct, "results screen uses the same score");
            }
            StringAssert.Contains($"before training: {summary.Completed[0].Correct} of {summary.Completed[0].Total}", Menu().Body);
            StringAssert.Contains($"after training: {summary.Completed[2].Correct} of {summary.Completed[2].Total}", Menu().Body);
        }

        [UnityTest]
        public IEnumerator DemoRunTrainsInTheTrainerSceneAndSavesNothing()
        {
            yield return OpenMenu();
            SetUpRun("", StudyCondition.Positioned3D, TestOrder.AThenB);
            Assert.IsTrue(Menu().StartRun());

            yield return BeginAndWaitForQuiz(catalog.AudioOnlyScene);
            AnswerAll(Quiz(), ClipLabel.Normal);
            yield return BackAtMenu(StudyMenuController.MenuScreen.Intro);

            yield return BeginAndWaitForQuiz(catalog.TrainerScene);
            var trainer = UnityEngine.Object.FindAnyObjectByType<TrainerController>();
            Assert.IsFalse(trainer.IsFreeListening, "no free listening during the training part");
            AnswerAll(Quiz(), ClipLabel.Both);
            yield return BackAtMenu(StudyMenuController.MenuScreen.Intro);
            StringAssert.Contains("Training complete", Menu().Body);
            StringAssert.Contains("Both crackle and wheeze:", Menu().Body);

            yield return BeginAndWaitForQuiz(catalog.AudioOnlyScene);
            AnswerAll(Quiz(), ClipLabel.Wheeze);
            yield return BackAtMenu(StudyMenuController.MenuScreen.Results);
            StringAssert.Contains("Demo run", Menu().Body);
            Assert.IsFalse(Directory.Exists(root) && Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(),
                "a demo run writes no files");
        }

        [UnityTest]
        public IEnumerator EndedRunResumesAtTheStoppedPart()
        {
            yield return OpenMenu();
            SetUpRun("P991", StudyCondition.AudioOnly, TestOrder.AThenB);
            Assert.IsTrue(Menu().StartRun());
            yield return BeginAndWaitForQuiz(catalog.AudioOnlyScene);
            AnswerAll(Quiz(), ClipLabel.Normal, 2);

            var pause = UnityEngine.Object.FindAnyObjectByType<PauseMenu>();
            pause.Pause();
            Assert.IsTrue(AudioListener.pause);
            Press(pause, "Leave");
            Press(pause, "Confirm");
            yield return BackAtMenu(StudyMenuController.MenuScreen.Home);
            StringAssert.Contains("Run ended", Menu().Body);
            Assert.IsFalse(AudioListener.pause);

            Menu().ShowSetup();
            Menu().CodeField.text = "P991";
            StringAssert.Contains("unfinished run", Menu().Body);
            Assert.IsTrue(Menu().ResumeRun());
            StringAssert.StartsWith("Part 1 of 3", Menu().Title);
            StringAssert.Contains("starts again", Menu().Body);

            for (int stage = 0; stage < 3; stage++)
            {
                yield return BeginAndWaitForQuiz(catalog.AudioOnlyScene);
                AnswerAll(Quiz(), ClipLabel.Crackle);
                yield return BackAtMenu(stage < 2 ? StudyMenuController.MenuScreen.Intro : StudyMenuController.MenuScreen.Results);
            }

            var summary = RunLog.Latest(runState.RunDirectory, "P991");
            Assert.IsTrue(summary.IsComplete);
            var rows = Rows(summary.FilePath);
            var records = rows.Select(r => r[RunCol("record")] + ":" + r[RunCol("status")]).ToList();
            CollectionAssert.IsSubsetOf(new[] { "stage_end:cancelled", "run_end:ended", "run_resume:", "stage_start:restart", "run_end:complete" }, records);
            Assert.AreEqual(1, records.Count(r => r == "stage_start:restart"));
            Assert.Less(records.IndexOf("run_end:ended"), records.IndexOf("run_resume:"));

            var cancelled = rows.First(r => r[RunCol("status")] == "cancelled")[RunCol("session_file")];
            var cancelledRows = Rows(Path.Combine(runState.SessionDirectory, cancelled));
            Assert.AreEqual("cancelled", cancelledRows.Last()[Col("status")]);
            Assert.AreEqual(2, cancelledRows.Count(r => r[0] == "answer"));
        }

        [UnityTest]
        public IEnumerator InterruptedPartIsMarkedWhenResumed()
        {
            // As if the app had stopped during the pre-test: a start and no end.
            var run = new StudyRun(RunLog.NewRunId("P992", DateTime.UtcNow), "P992", StudyCondition.Positioned3D, TestOrder.AThenB);
            var log = new RunLog(runState.RunDirectory, run, "test");
            log.RunStarted();
            log.StageStarted(StageKind.PreTest, "pretest-a-v1", false);

            yield return OpenMenu();
            Menu().ShowSetup();
            Menu().CodeField.text = "P992";
            Assert.IsTrue(Menu().ResumeRun());
            Assert.AreEqual(StudyCondition.Positioned3D, runState.Current.Condition, "a resume keeps the run's own settings");
            Assert.AreEqual(StageKind.PreTest, runState.Current.NextStage);

            var records = Rows(log.FilePath).Select(r => r[RunCol("record")] + ":" + r[RunCol("status")]).ToList();
            CollectionAssert.AreEqual(new[] { "run_start:", "stage_start:", "run_resume:", "stage_end:interrupted" }, records);
        }

        [UnityTest]
        public IEnumerator TrainerSceneDoesNotStartAPartThatBelongsElsewhere()
        {
            var run = new StudyRun("DEMO-run-x", "", StudyCondition.Positioned3D, TestOrder.AThenB);
            runState.Begin(run, resumed: false);
            LogAssert.Expect(LogType.Error, "StudyStageRunner: this scene does not hold the run's next part.");
            SceneManager.LoadScene(catalog.TrainerScene, LoadSceneMode.Single);
            yield return WaitFor(() => SceneManager.GetActiveScene().name == catalog.TrainerScene, "the trainer scene");
            yield return BackAtMenu(StudyMenuController.MenuScreen.Intro);
            Assert.AreEqual(0, run.StageIndex, "the pre-test cannot be skipped");
            Assert.IsFalse(run.StageInProgress);
        }

        [UnityTest]
        public IEnumerator PauseOutsideARunReturnsToTheMenu()
        {
            SceneManager.LoadScene(catalog.AudioOnlyScene, LoadSceneMode.Single);
            yield return WaitFor(() => SceneManager.GetActiveScene().name == catalog.AudioOnlyScene && Quiz() != null, "audio-only scene");
            yield return null;
            Assert.IsTrue(Quiz().Panel.CancelButton != null);
            var pause = UnityEngine.Object.FindAnyObjectByType<PauseMenu>();
            Assert.IsFalse(pause.RunMode);
            pause.Pause();
            Press(pause, "Leave");
            yield return BackAtMenu(StudyMenuController.MenuScreen.Home);
        }

        static void Press(PauseMenu pause, string buttonName)
        {
            var button = pause.GetComponentsInChildren<Button>(true).First(b => b.name == buttonName);
            Assert.IsTrue(button.gameObject.activeInHierarchy, buttonName + " should be showing");
            button.onClick.Invoke();
        }
    }
}

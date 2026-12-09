using System;
using System.IO;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Quiz;
using AuscultaVR.UI;
using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>
    /// Sits in the 3D trainer and the audio-only scene. During a study run it starts the run's next
    /// stage as soon as the scene opens, with no free listening, session buttons or cancel button,
    /// records how the stage ended, and returns to the menu. Outside a run it only offers the pause
    /// menu's way back to the menu.
    /// </summary>
    public sealed class StudyStageRunner : MonoBehaviour
    {
        [SerializeField] StudyRunSO runState;
        [SerializeField] StudyRunPlanSO plan;
        [SerializeField] SceneCatalogSO catalog;
        [SerializeField] QuizController quiz;
        [SerializeField] PauseMenu pauseMenu;
        [Tooltip("True in the 3D trainer scene, false in the audio-only scene.")]
        [SerializeField] bool trainerScene;

        StageKind stage;
        SessionConfig config;
        bool running, ending, leaving, quitting;

        /// <summary>True while this scene is running a stage of a study run.</summary>
        public bool RunningStage => running;

        void OnEnable()
        {
            if (quiz == null || pauseMenu == null || runState == null || plan == null || catalog == null)
            {
                Debug.LogError("StudyStageRunner: run state, plan, catalog, quiz and pause menu must be assigned.", this);
                enabled = false;
                return;
            }
            quiz.SessionEnded += OnSessionEnded;
            pauseMenu.Resumed += OnResumed;
            pauseMenu.LeaveRequested += OnLeaveRequested;
        }

        void OnDisable()
        {
            if (quiz != null) quiz.SessionEnded -= OnSessionEnded;
            if (pauseMenu != null)
            {
                pauseMenu.Resumed -= OnResumed;
                pauseMenu.LeaveRequested -= OnLeaveRequested;
            }
        }

        void OnApplicationQuit() => quitting = true;

        void Start()
        {
            var run = runState.Current;
            pauseMenu.RunMode = run != null;
            if (run == null) return;

            if (run.NextStage == null || StudyRun.UsesTrainerScene(run.NextStage.Value, run.Condition) != trainerScene)
            {
                Debug.LogError("StudyStageRunner: this scene does not hold the run's next part.", this);
                ReturnToMenu("The run's next part belongs to another scene, so it was not started.");
                return;
            }

            stage = run.NextStage.Value;
            config = plan.For(stage, run.Condition, run.Order);
            if (config == null || !run.TryStartStage(stage))
            {
                ReturnToMenu("This part of the run could not start. Check the study run plan.");
                return;
            }

            quiz.Panel.CancelAllowed = false;
            quiz.LogDirectory = runState.SessionDirectory;
            runState.Log?.StageStarted(stage, config.ConfigId, run.PreviousStarts > 0);
            running = true;
            if (!quiz.StartSession(config, run.ParticipantCode))
            {
                running = false;
                run.StopStage();
                runState.Log?.StageEnded(stage, config.ConfigId, "cancelled", null);
                ReturnToMenu("This part of the run could not start: it has no clips.");
            }
        }

        void OnSessionEnded(SessionOutcome outcome)
        {
            if (!running) return;
            running = false;
            var run = runState.Current;
            var result = Result(outcome);
            if (outcome.Completed && run.CompleteStage(result))
            {
                runState.Log?.StageEnded(stage, config.ConfigId, "complete", result);
                runState.LastResult = result;
                if (run.IsComplete) runState.Log?.RunEnded("complete");
            }
            else
            {
                run.StopStage();
                runState.Log?.StageEnded(stage, config.ConfigId, "cancelled", result);
            }
            if (!ending && !quitting) ReturnToMenu(null);
        }

        void OnResumed(long pausedMs)
        {
            if (running) runState.Log?.Paused(stage, pausedMs);
        }

        void OnLeaveRequested()
        {
            var run = runState.Current;
            if (run == null)
            {
                quiz.Close();
                ReturnToMenu(null);
                return;
            }

            ending = true;
            quiz.Close();
            run.End();
            runState.Log?.RunEnded("ended");
            ReturnToMenu(run.Saving
                ? $"Run ended. To finish it later, enter {run.ParticipantCode} on the setup screen and resume."
                : "Demo run ended.");
        }

        void ReturnToMenu(string notice)
        {
            if (leaving) return;
            leaving = true;
            if (notice != null) runState.Notice = notice;
            pauseMenu.Cover("Please wait…");
            SceneLoader.Load(catalog.MenuScene);
        }

        StageResult Result(SessionOutcome outcome)
        {
            var result = new StageResult
            {
                Stage = stage,
                ConfigId = config.ConfigId,
                SessionFile = string.IsNullOrEmpty(outcome.LogPath) ? "" : Path.GetFileName(outcome.LogPath),
                SaveFailed = outcome.SaveFailed,
            };
            if (outcome.Score == null) return result;
            result.Correct = outcome.Score.Correct;
            result.Total = outcome.Score.Total;
            int labels = Enum.GetValues(typeof(ClipLabel)).Length;
            result.CorrectByLabel = new int[labels];
            result.TotalByLabel = new int[labels];
            for (int i = 0; i < labels; i++)
            {
                result.CorrectByLabel[i] = outcome.Score.CorrectFor((ClipLabel)i);
                result.TotalByLabel[i] = outcome.Score.TotalFor((ClipLabel)i);
            }
            return result;
        }

        internal void Configure(StudyRunSO state, StudyRunPlanSO runPlan, SceneCatalogSO scenes, QuizController quizController,
            PauseMenu pause, bool isTrainerScene)
        {
            runState = state;
            plan = runPlan;
            catalog = scenes;
            quiz = quizController;
            pauseMenu = pause;
            trainerScene = isTrainerScene;
        }
    }
}

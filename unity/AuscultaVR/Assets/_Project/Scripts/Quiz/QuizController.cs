using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.Study;
using AuscultaVR.UI;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace AuscultaVR.Quiz
{
    /// <summary>How a session ended, for whatever started it.</summary>
    public struct SessionOutcome
    {
        public SessionConfig Session;
        /// <summary>True when every question was answered; false when it was cancelled.</summary>
        public bool Completed;
        public ScoreKeeper Score;
        /// <summary>The session file, or null when nothing was saved.</summary>
        public string LogPath;
        public bool SaveFailed;
    }

    /// <summary>
    /// Runs a quiz session: draws the round from the session's pool, drives the stage that presents
    /// the sound, keeps the panel up to date and logs answers. The same class serves both
    /// conditions. Clip ids and labels reach the panel only after an answer is submitted. A blank
    /// participant code is a practice round and saves nothing.
    /// </summary>
    public sealed class QuizController : MonoBehaviour, IListeningOverride
    {
        [Tooltip("Sessions offered in this scene, in panel button order.")]
        [SerializeField] SessionConfig[] sessions = Array.Empty<SessionConfig>();
        [Tooltip("Component implementing IQuizStage.")]
        [SerializeField] MonoBehaviour stageComponent;
        [SerializeField] QuizPanel panel;
        [SerializeField] AppStateSO appState;
        [Tooltip("Scene opened by the panel's switch button.")]
        [SerializeField] string switchScene;

        readonly Stopwatch clock = new Stopwatch();

        IQuizStage stage;
        SessionConfig session;
        SessionLogger logger;
        QuizRound round;
        ClipLabel? selected;
        long questionShownMs;
        long firstPlayMs;

        /// <summary>The round in progress or just finished; null otherwise.</summary>
        public QuizRound Round => round;
        public bool IsRunning => round != null && round.State != QuizState.Finished;

        /// <summary>The file of the current or last saved session, if any.</summary>
        public string LastLogPath { get; private set; }

        public float Volume => session != null ? session.Playback.volume : 1f;

        public QuizPanel Panel => panel;

        /// <summary>Raised once when a session finishes or is cancelled.</summary>
        public event Action<SessionOutcome> SessionEnded;

        /// <summary>Where session files go; tests point this elsewhere.</summary>
        internal string LogDirectory { get; set; }

        void Awake()
        {
            stage = stageComponent as IQuizStage;
            LogDirectory = Path.Combine(Application.persistentDataPath, "sessions");
        }

        void OnEnable()
        {
            if (stage == null || sessions.Length == 0)
            {
                Debug.LogError("QuizController: stage and sessions must be assigned.", this);
                enabled = false;
                return;
            }
            if (panel != null)
            {
                panel.StartRequested += OnStartRequested;
                panel.AnswerChosen += ChooseAnswer;
                panel.SubmitRequested += Submit;
                panel.NextRequested += Next;
                panel.CancelRequested += Close;
                panel.SwitchRequested += SwitchScene;
                panel.ShowIdle();
            }
        }

        void OnDisable()
        {
            if (panel != null)
            {
                panel.StartRequested -= OnStartRequested;
                panel.AnswerChosen -= ChooseAnswer;
                panel.SubmitRequested -= Submit;
                panel.NextRequested -= Next;
                panel.CancelRequested -= Close;
                panel.SwitchRequested -= SwitchScene;
            }
            if (stage != null) Close();
        }

        /// <summary>Starts the first session as practice, saving nothing.</summary>
        public void StartQuiz() => StartSession(0, "");

        /// <summary>Starts a session. Returns false if the code is invalid or there are no clips.</summary>
        public bool StartSession(int index, string participantCode)
        {
            if (index < 0 || index >= sessions.Length) return false;
            return StartSession(sessions[index], participantCode);
        }

        /// <summary>Starts the given session, which need not be one of this scene's buttons.</summary>
        public bool StartSession(SessionConfig chosen, string participantCode)
        {
            if (round != null || chosen == null || stage == null) return false;
            bool saving = !string.IsNullOrEmpty(participantCode);
            if (saving && !ParticipantCode.IsValid(participantCode))
            {
                if (panel != null) panel.ShowMessage("Codes look like P001. Leave blank to practise.");
                return false;
            }

            int seed = QuizBuilder.ResolveSeed(chosen.Selection);
            var plan = QuizBuilder.Build(chosen.Clips, chosen.Quiz, seed);
            foreach (var warning in plan.Warnings)
                Debug.LogWarning($"QuizController: {chosen.ConfigId}: {warning}.", chosen);
            if (plan.Clips.Count == 0)
            {
                if (panel != null) panel.ShowMessage("No clips available for this session.");
                return false;
            }

            session = chosen;
            round = new QuizRound(plan.Clips, 1 + session.Quiz.maxReplaysPerQuestion);
            clock.Restart();
            if (saving)
                logger = OpenLog(participantCode, seed, plan.Clips.Count);
            MoveTo(AppPhase.Assessment);
            stage.Begin(this);
            ShowQuestion();
            return true;
        }

        public void ChooseAnswer(ClipLabel label)
        {
            if (round == null || !round.CanAnswer) return;
            selected = label;
            UpdatePanel();
        }

        public void Submit()
        {
            if (round == null || selected == null || !round.Submit(selected.Value)) return;
            long now = clock.ElapsedMilliseconds;
            logger?.LogAnswer(new AnswerRecord
            {
                QuestionNumber = round.Index + 1,
                ClipId = round.Current.ClipId,
                SubjectId = round.Current.SubjectId,
                PositionId = HidesPosition ? "" : round.Current.PositionId,
                TrueLabel = ClipLabels.ToId(round.Current.Label),
                ChosenLabel = ClipLabels.ToId(round.LastChosen.Value),
                Correct = round.LastCorrect,
                PlaysUsed = round.PlaysUsed,
                FirstPlayMs = firstPlayMs,
                LatencyMs = now - questionShownMs,
                ElapsedMs = now,
            });
            stage.Refresh();
            if (panel != null)
                panel.ShowFeedback(round.LastChosen.Value, round.Current.Label, round.LastCorrect, session.Quiz.showFeedback, round.Index + 1 < round.Count);
        }

        public void Next()
        {
            if (round == null || !round.Next()) return;
            if (round.State != QuizState.Finished)
            {
                ShowQuestion();
                return;
            }

            bool lost = logger != null && logger.Failed;
            string path = logger != null ? LastLogPath : null;
            FinishLog("complete");
            MoveTo(AppPhase.Results);
            stage.End();
            if (panel != null)
            {
                if (session.Quiz.showFeedback) panel.ShowSummary(round.Score);
                else panel.ShowComplete();
                if (lost) panel.ShowMessage("Warning: results could not be saved.");
            }
            SessionEnded?.Invoke(new SessionOutcome { Session = session, Completed = true, Score = round.Score, LogPath = path, SaveFailed = lost });
        }

        /// <summary>Cancels a running session or closes the results, and returns to the idle state.</summary>
        public void Close()
        {
            if (round == null) return;
            bool wasRunning = IsRunning;
            var outcome = new SessionOutcome { Session = session, Completed = false, Score = round.Score,
                LogPath = logger != null ? LastLogPath : null, SaveFailed = logger != null && logger.Failed };
            if (wasRunning) FinishLog("cancelled");
            round = null;
            selected = null;
            if (wasRunning) stage.End();
            MoveTo(AppPhase.Ready);
            if (panel != null) panel.ShowIdle();
            if (wasRunning) SessionEnded?.Invoke(outcome);
        }

        public ListeningDecision Decide(ZoneTrigger zone)
        {
            if (round == null || round.State != QuizState.Listening)
                return default;
            var target = round.Current.Zone;
            if (zone.Zone != target)
                return new ListeningDecision { Message = $"Listen at: {target.DisplayName}" };
            var clip = RequestPlay();
            return clip != null
                ? new ListeningDecision { Clip = clip, Loop = false }
                : new ListeningDecision { Message = "No plays left" };
        }

        public ClipEntry RequestPlay()
        {
            if (round == null || !round.CanPlay) return null;
            round.RegisterPlayStarted();
            if (firstPlayMs < 0) firstPlayMs = clock.ElapsedMilliseconds - questionShownMs;
            UpdatePanel();
            return round.Current;
        }

        bool HidesPosition => session.Condition == StudyCondition.AudioOnly;

        SessionLogger OpenLog(string code, int seed, int questionCount)
        {
            var log = new SessionLogger(LogDirectory, new SessionInfo
            {
                ParticipantCode = code,
                Condition = session.Condition.ToString(),
                SessionType = session.SessionType.ToString(),
                ConfigId = session.ConfigId,
                PoolId = session.Pool != null ? session.Pool.PoolId : "",
                Seed = seed,
                SoftwareVersion = Application.version,
                QuestionCount = questionCount,
                StartedUtc = DateTime.UtcNow,
            });
            LastLogPath = log.FilePath;
            if (log.Failed && panel != null)
                panel.ShowMessage("Warning: results cannot be saved.");
            return log;
        }

        void FinishLog(string status)
        {
            logger?.Finish(status, clock.ElapsedMilliseconds);
            logger = null;
        }

        void ShowQuestion()
        {
            selected = null;
            questionShownMs = clock.ElapsedMilliseconds;
            firstPlayMs = -1;
            UpdatePanel();
            stage.ShowQuestion(round.Current);
        }

        void UpdatePanel()
        {
            if (panel != null)
                panel.ShowQuestion(round.Index + 1, round.Count, HidesPosition ? null : round.Current.Zone.DisplayName,
                    round.PlaysUsed, round.MaxPlays, round.CanPlay, selected);
        }

        void OnStartRequested(int index) => StartSession(index, panel.ParticipantCodeText);

        void SwitchScene()
        {
            if (!string.IsNullOrEmpty(switchScene))
                SceneLoader.Load(switchScene);
        }

        // Quietly skipped when a scene is played directly and the app never left Boot.
        void MoveTo(AppPhase phase)
        {
            if (appState != null && appState.State.CanTransitionTo(phase))
                appState.Request(phase);
        }

        internal void Configure(SessionConfig[] offered, MonoBehaviour quizStage, QuizPanel quizPanel, AppStateSO state, string otherScene)
        {
            sessions = offered;
            stageComponent = quizStage;
            stage = quizStage as IQuizStage;
            panel = quizPanel;
            appState = state;
            switchScene = otherScene;
        }
    }
}

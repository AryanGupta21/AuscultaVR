using System;
using System.Text;
using AuscultaVR.Core;
using AuscultaVR.Data;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.Study
{
    /// <summary>
    /// The Menu scene: the home screen, the researcher's setup for a study run, the introduction to
    /// each part of a run, and the results at the end. Which screen shows follows from the run held
    /// in <see cref="StudyRunSO"/>, so returning here from any scene lands on the right one.
    /// </summary>
    public sealed class StudyMenuController : MonoBehaviour
    {
        public enum MenuScreen
        {
            Home,
            Setup,
            Intro,
            Results,
        }

        static readonly Color ChoiceNormal = new Color(0.16f, 0.23f, 0.31f);
        static readonly Color ChoiceSelected = new Color(0.14f, 0.50f, 0.60f);

        [SerializeField] StudyRunSO runState;
        [SerializeField] StudyRunPlanSO plan;
        [SerializeField] SceneCatalogSO catalog;
        [SerializeField] AppStateSO appState;
        [SerializeField] Text title;
        [SerializeField] Text body;
        [SerializeField] InputField codeField;
        [SerializeField] GameObject setupRows;
        [Tooltip("3D trainer, then audio-only.")]
        [SerializeField] Button[] conditionButtons = new Button[2];
        [Tooltip("A then B, then B then A.")]
        [SerializeField] Button[] orderButtons = new Button[2];
        [SerializeField] Button toneButton;
        [Tooltip("Up to four buttons whose captions and actions change with the screen.")]
        [SerializeField] Button[] actionButtons = new Button[4];
        [SerializeField] AudioSource toneSource;

        readonly Action[] actions = new Action[4];
        StudyCondition? condition;
        TestOrder? order;
        RunSummary previous;
        bool confirmEnd;
        AudioClip tone;

        public MenuScreen Current { get; private set; }
        public string Title => title.text;
        public string Body => body.text;

        /// <summary>The researcher's choices on the setup screen; null until chosen.</summary>
        public StudyCondition? ChosenCondition => condition;
        public TestOrder? ChosenOrder => order;

        internal InputField CodeField => codeField;

        void Awake()
        {
            for (int i = 0; i < actionButtons.Length; i++)
            {
                int index = i;
                actionButtons[i].onClick.AddListener(() => actions[index]?.Invoke());
            }
            conditionButtons[0].onClick.AddListener(() => Choose(StudyCondition.Positioned3D));
            conditionButtons[1].onClick.AddListener(() => Choose(StudyCondition.AudioOnly));
            orderButtons[0].onClick.AddListener(() => Choose(TestOrder.AThenB));
            orderButtons[1].onClick.AddListener(() => Choose(TestOrder.BThenA));
            toneButton.onClick.AddListener(ToggleTone);
            codeField.onValueChanged.AddListener(_ => RefreshSetup());
        }

        void Start()
        {
            AudioListener.pause = false;
            var phase = appState != null ? appState.State.Current : AppPhase.Boot;
            if (phase != AppPhase.Boot && phase != AppPhase.Ready && appState.State.CanTransitionTo(AppPhase.Ready))
                appState.Request(AppPhase.Ready);

            var run = runState.Current;
            if (run == null) ShowHome();
            else if (run.IsComplete) ShowResults();
            else if (run.Ended) ShowHome();
            else ShowIntro();
        }

        void OnDestroy()
        {
            if (tone != null) Destroy(tone);
        }

        // ---------- Screens ----------

        public void ShowHome()
        {
            Current = MenuScreen.Home;
            string notice = runState.Notice;
            runState.Clear();
            Layout(setup: false);
            title.text = "AuscultaVR";
            body.text = (string.IsNullOrEmpty(notice) ? "" : notice + "\n\n") +
                        "Lung sound listening trainer. A research and teaching prototype, not a diagnostic tool.";
            SetActions(("Start study run", ShowSetup), ("Free listening (3D trainer)", () => Load(catalog.TrainerScene)),
                ("Audio-only practice", () => Load(catalog.AudioOnlyScene)), ("Quit", Application.Quit));
        }

        public void ShowSetup()
        {
            Current = MenuScreen.Setup;
            condition = null;
            order = null;
            codeField.text = "";
            Layout(setup: true);
            title.text = "Study run setup";
            RefreshSetup();
        }

        void ShowIntro()
        {
            Current = MenuScreen.Intro;
            confirmEnd = false;
            StopTone();
            var run = runState.Current;
            var stage = run.NextStage.Value;
            Layout(setup: false);
            title.text = $"Part {(int)stage + 1} of {StudyRun.Stages.Length}: {StageName(stage)}";
            var text = new StringBuilder();
            var last = runState.LastResult;
            if (last != null)
            {
                text.AppendLine($"{StageName(last.Stage)} complete.");
                if (last.Stage == StageKind.Training) AppendScore(text, last);
                if (last.SaveFailed) text.AppendLine("Warning: results of that part could not be saved. Tell the researcher.");
                text.AppendLine();
            }
            if (run.PreviousStarts > 0) text.AppendLine("This part starts again from the beginning.\n");
            var config = plan.For(stage, run.Condition, run.Order);
            text.Append(Instructions(stage, run.Condition, config.Quiz.questionCount, 1 + config.Quiz.maxReplaysPerQuestion));
            body.text = text.ToString();
            SetActions(("Begin", BeginStage), ("End run", EndRunFromIntro));
        }

        void ShowResults()
        {
            Current = MenuScreen.Results;
            var run = runState.Current;
            Layout(setup: false);
            title.text = "Run complete";
            var pre = run.ResultFor(StageKind.PreTest);
            var training = run.ResultFor(StageKind.Training);
            var post = run.ResultFor(StageKind.PostTest);
            var text = new StringBuilder();
            text.AppendLine($"Listening test before training: {pre.Correct} of {pre.Total}");
            text.AppendLine($"Listening test after training: {post.Correct} of {post.Total}");
            text.AppendLine($"Training: {training.Correct} of {training.Total}");
            text.AppendLine();
            text.AppendLine("Thank you. Please tell the researcher you have finished.");
            text.AppendLine();
            if (!run.Saving) text.Append("Demo run: nothing was saved.");
            else
            {
                bool failed = pre.SaveFailed || training.SaveFailed || post.SaveFailed || (runState.Log != null && runState.Log.Failed);
                text.Append(failed ? "Warning: some results could not be saved." : $"Saved as run {run.RunId}.");
            }
            body.text = text.ToString();
            SetActions(("Back to menu", ShowHome));
        }

        // ---------- Setup ----------

        void RefreshSetup()
        {
            if (Current != MenuScreen.Setup) return;
            string code = codeField.text.Trim();
            bool demo = code.Length == 0;
            bool valid = demo || ParticipantCode.IsValid(code);
            previous = valid && !demo ? RunLog.Latest(runState.RunDirectory, code) : null;
            bool resumable = previous != null && !previous.IsComplete && previous.Completed.Count < StudyRun.Stages.Length;

            Paint(conditionButtons[0], condition == StudyCondition.Positioned3D);
            Paint(conditionButtons[1], condition == StudyCondition.AudioOnly);
            Paint(orderButtons[0], order == TestOrder.AThenB);
            Paint(orderButtons[1], order == TestOrder.BThenA);

            var text = new StringBuilder();
            if (!valid) text.AppendLine("Codes look like P001.");
            else if (demo) text.AppendLine("No code: a demo run. Nothing is saved.");
            else if (resumable)
                text.AppendLine($"{code} has an unfinished run ({ConditionName(previous.Condition)}, {OrderName(previous.Order)}). " +
                                "Resume it with its own settings, or start a new run.");
            else if (previous != null) text.AppendLine($"{code} already has a completed run. A new run is saved separately.");
            else text.AppendLine($"Results will be saved for {code}.");
            if (condition == null || order == null) text.AppendLine("Choose the condition and the test order.");
            text.Append("Play the tone and set the computer volume so it is clear and comfortable. Keep it the same for the whole run.");
            body.text = text.ToString();

            bool ready = valid && condition != null && order != null;
            if (resumable)
            {
                var next = StudyRun.Stages[previous.Completed.Count];
                SetActions(($"Resume at {StageName(next)}", () => ResumeRun()), ("Start new run", () => StartRun()), ("Back", ShowHome));
                actionButtons[1].interactable = ready;
            }
            else
            {
                SetActions((previous != null ? "Start another run" : "Start run", () => StartRun()), ("Back", ShowHome));
                actionButtons[0].interactable = ready;
            }
        }

        public void Choose(StudyCondition chosen)
        {
            condition = chosen;
            RefreshSetup();
        }

        public void Choose(TestOrder chosen)
        {
            order = chosen;
            RefreshSetup();
        }

        /// <summary>Starts a new run with the setup screen's choices.</summary>
        public bool StartRun()
        {
            string code = codeField.text.Trim();
            if (Current != MenuScreen.Setup || condition == null || order == null || (code.Length > 0 && !ParticipantCode.IsValid(code)))
                return false;
            var problems = plan.Validate();
            if (problems.Count > 0)
            {
                body.text = "The study run plan has problems:\n" + string.Join("\n", problems);
                return false;
            }
            string runId = RunLog.NewRunId(code.Length > 0 ? code : "DEMO", DateTime.UtcNow);
            runState.Begin(new StudyRun(runId, code, condition.Value, order.Value), resumed: false);
            ShowIntro();
            return true;
        }

        /// <summary>Continues the code's unfinished run at its next part, with that run's own settings.</summary>
        public bool ResumeRun()
        {
            if (Current != MenuScreen.Setup || previous == null || previous.IsComplete) return false;
            StudyRun run;
            try
            {
                run = StudyRun.Restore(previous.RunId, previous.ParticipantCode, previous.Condition, previous.Order,
                    previous.Completed.ToArray(), previous.PreviousStarts);
            }
            catch (ArgumentException)
            {
                body.text = "That run's file is out of order and cannot be resumed. Start a new run.";
                return false;
            }
            if (run.IsComplete) return false;
            runState.Begin(run, resumed: true);
            if (previous.OpenStage.HasValue)
                runState.Log?.StageEnded(previous.OpenStage.Value, "", "interrupted", null);
            ShowIntro();
            return true;
        }

        // ---------- Run ----------

        /// <summary>Opens the scene that holds the run's next part.</summary>
        public void BeginStage()
        {
            var run = runState.Current;
            if (Current != MenuScreen.Intro || run == null || run.NextStage == null) return;
            Load(StudyRun.UsesTrainerScene(run.NextStage.Value, run.Condition) ? catalog.TrainerScene : catalog.AudioOnlyScene);
        }

        void EndRunFromIntro()
        {
            if (!confirmEnd)
            {
                confirmEnd = true;
                actionButtons[1].GetComponentInChildren<Text>().text = "Press again to end the run";
                return;
            }
            var run = runState.Current;
            run.End();
            runState.Log?.RunEnded("ended");
            runState.Notice = run.Saving
                ? $"Run ended. To finish it later, enter {run.ParticipantCode} on the setup screen and resume."
                : "Demo run ended.";
            ShowHome();
        }

        void Load(string scene)
        {
            StopTone();
            SceneLoader.Load(scene);
        }

        // ---------- Tone ----------

        void ToggleTone()
        {
            if (toneSource == null) return;
            if (toneSource.isPlaying)
            {
                StopTone();
                return;
            }
            if (tone == null) tone = LevelCheckTone.Create();
            toneSource.clip = tone;
            toneSource.loop = true;
            toneSource.spatialBlend = 0f;
            toneSource.volume = 1f;
            toneSource.Play();
            toneButton.GetComponentInChildren<Text>().text = "Stop tone";
        }

        void StopTone()
        {
            if (toneSource != null) toneSource.Stop();
            if (toneButton != null) toneButton.GetComponentInChildren<Text>().text = "Play level-check tone";
        }

        // ---------- Helpers ----------

        void Layout(bool setup)
        {
            setupRows.SetActive(setup);
            if (!setup) StopTone();
        }

        void SetActions(params (string Caption, Action Action)[] items)
        {
            for (int i = 0; i < actionButtons.Length; i++)
            {
                bool used = i < items.Length;
                actionButtons[i].gameObject.SetActive(used);
                actionButtons[i].interactable = true;
                actions[i] = used ? items[i].Action : null;
                if (used) actionButtons[i].GetComponentInChildren<Text>().text = items[i].Caption;
            }
        }

        static void Paint(Button button, bool chosen)
        {
            var colors = button.colors;
            colors.normalColor = chosen ? ChoiceSelected : ChoiceNormal;
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
        }

        static void AppendScore(StringBuilder text, StageResult result)
        {
            text.AppendLine($"Score: {result.Correct} of {result.Total}");
            if (result.TotalByLabel.Length == 0) return;
            foreach (ClipLabel label in Enum.GetValues(typeof(ClipLabel)))
            {
                int i = (int)label;
                string name = label == ClipLabel.Both ? "Both crackle and wheeze" : label.ToString();
                text.AppendLine($"  {name}: {result.CorrectByLabel[i]} of {result.TotalByLabel[i]}");
            }
        }

        internal static string StageName(StageKind stage)
        {
            switch (stage)
            {
                case StageKind.PreTest: return "Listening test";
                case StageKind.Training: return "Training";
                default: return "Final listening test";
            }
        }

        static string ConditionName(StudyCondition value) => value == StudyCondition.Positioned3D ? "3D trainer" : "audio-only";
        static string OrderName(TestOrder value) => value == TestOrder.AThenB ? "tests A then B" : "tests B then A";

        internal static string Instructions(StageKind stage, StudyCondition condition, int questions, int plays)
        {
            const string answer = "Choose Normal, Crackle, Wheeze or Both (crackle and wheeze), then press Submit.";
            switch (stage)
            {
                case StageKind.PreTest:
                    return $"You will hear {questions} lung sound recordings, one at a time. Press Play to listen, up to {plays} times each. " +
                           answer + " This is a test, so you will not be told whether you are right.\n\nPress Esc to pause.";
                case StageKind.PostTest:
                    return $"You will hear {questions} different recordings. As before, press Play to listen, up to {plays} times each. " +
                           answer + " You will not be told whether you are right.\n\nPress Esc to pause.";
                default:
                    return condition == StudyCondition.Positioned3D
                        ? $"{questions} practice questions on a 3D patient, with feedback. Each question names a place on the chest or back, " +
                          "marked with a ring. Drag with the right mouse button to turn the view, scroll to zoom, or press 1 to 5 for set views. " +
                          $"Hold the left mouse button on the ring to place the stethoscope; the sound plays while it stays there, up to {plays} times. " +
                          answer + " You will then see the correct answer.\n\nPress Esc to pause."
                        : $"{questions} practice questions with feedback. Press Play to listen, up to {plays} times each. " +
                          answer + " You will then see the correct answer.\n\nPress Esc to pause.";
            }
        }

        internal void Configure(StudyRunSO state, StudyRunPlanSO runPlan, SceneCatalogSO scenes, AppStateSO app, Text titleText,
            Text bodyText, InputField code, GameObject rows, Button[] conditions, Button[] orders, Button toneToggle,
            Button[] buttons, AudioSource source)
        {
            runState = state;
            plan = runPlan;
            catalog = scenes;
            appState = app;
            title = titleText;
            body = bodyText;
            codeField = code;
            setupRows = rows;
            conditionButtons = conditions;
            orderButtons = orders;
            toneButton = toneToggle;
            actionButtons = buttons;
            toneSource = source;
        }
    }
}

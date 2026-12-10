using System;
using AuscultaVR.Data;
using AuscultaVR.Quiz;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>Flat quiz panel. Shows what it is told and reports clicks; holds no quiz rules.</summary>
    public sealed class QuizPanel : MonoBehaviour
    {
        static readonly Color Normal = new Color(0.16f, 0.23f, 0.31f);
        static readonly Color Selected = new Color(0.14f, 0.50f, 0.60f);

        [SerializeField] Text title;
        [SerializeField] Text body;
        [SerializeField] Button[] answers = new Button[4];
        [SerializeField] string idleTitle = "Free listening";
        [SerializeField] InputField codeField;
        [Tooltip("One per session offered in this scene, in the QuizController's order.")]
        [SerializeField] Button[] startButtons = new Button[0];
        [Tooltip("Opens the other scene. Optional.")]
        [SerializeField] Button switchButton;
        [Tooltip("Play button of the audio-only condition. Optional.")]
        [SerializeField] Button playButton;
        [SerializeField] Button submitButton;
        [SerializeField] Button nextButton;
        [SerializeField] Button cancelButton;

        public event Action<int> StartRequested;
        public event Action SwitchRequested;
        public event Action PlayRequested;
        public event Action<ClipLabel> AnswerChosen;
        public event Action SubmitRequested;
        public event Action NextRequested;
        public event Action CancelRequested;

        public string Title => title.text;
        public string Body => body.text;
        public Button StartButton => startButtons[0];
        public Button PlayButton => playButton;
        public InputField CodeField => codeField;

        /// <summary>The typed participant code, trimmed.</summary>
        public string ParticipantCodeText => codeField != null ? codeField.text.Trim() : "";

        public Button SubmitButton => submitButton;
        public Button NextButton => nextButton;
        public Button CancelButton => cancelButton;
        public Button AnswerButton(ClipLabel label) => answers[(int)label];

        /// <summary>False during a study run, where the pause menu is the only way out of a session.</summary>
        public bool CancelAllowed { get; set; } = true;

        void Awake()
        {
            for (int i = 0; i < startButtons.Length; i++)
            {
                int index = i;
                startButtons[i].onClick.AddListener(() => StartRequested?.Invoke(index));
            }
            if (switchButton != null) switchButton.onClick.AddListener(() => SwitchRequested?.Invoke());
            if (playButton != null) playButton.onClick.AddListener(() => PlayRequested?.Invoke());
            submitButton.onClick.AddListener(() => SubmitRequested?.Invoke());
            nextButton.onClick.AddListener(() => NextRequested?.Invoke());
            cancelButton.onClick.AddListener(() => CancelRequested?.Invoke());
            for (int i = 0; i < answers.Length; i++)
            {
                var label = (ClipLabel)i;
                answers[i].onClick.AddListener(() => AnswerChosen?.Invoke(label));
            }
        }

        public void ShowIdle()
        {
            Layout(answersShown: false, start: true, submit: false, next: false, cancel: false);
            title.text = idleTitle;
            body.text = "Enter a participant code to save results, or leave it blank to practise.";
        }

        public void ShowMessage(string message) => body.text = message;

        /// <param name="position">Name of the zone to listen at; null when no position is shown.</param>
        public void ShowQuestion(int number, int count, string position, int playsUsed, int maxPlays, bool canPlay, ClipLabel? chosen)
        {
            Layout(answersShown: true, start: false, submit: true, next: false, cancel: true);
            title.text = $"Question {number} of {count}";
            string where = position != null ? $"Listen at: {position}\n" : "";
            body.text = $"{where}Plays: {playsUsed} of {maxPlays}\n\nWhat do you hear?";
            for (int i = 0; i < answers.Length; i++)
                Paint(answers[i], chosen == (ClipLabel)i);
            submitButton.interactable = chosen.HasValue;
            if (playButton != null)
            {
                playButton.gameObject.SetActive(true);
                playButton.interactable = canPlay;
            }
        }

        public void ShowFeedback(ClipLabel chosen, ClipLabel truth, bool correct, bool reveal, bool hasNext)
        {
            Layout(answersShown: false, start: false, submit: false, next: true, cancel: true);
            nextButton.GetComponentInChildren<Text>().text = hasNext ? "Next" : "See results";
            body.text = reveal
                ? $"Your answer: {Name(chosen)}\n{(correct ? "Correct" : "Incorrect")}\nThis recording: {Name(truth)}"
                : $"Your answer: {Name(chosen)}\nAnswer recorded.";
        }

        public void ShowSummary(ScoreKeeper score)
        {
            Layout(answersShown: false, start: false, submit: false, next: false, cancel: true);
            cancelButton.GetComponentInChildren<Text>().text = "Back to listening";
            title.text = $"Score: {score.Correct} of {score.Total}";
            var text = new System.Text.StringBuilder();
            foreach (ClipLabel label in Enum.GetValues(typeof(ClipLabel)))
                text.AppendLine($"{Name(label)}: {score.CorrectFor(label)} of {score.TotalFor(label)}");
            body.text = text.ToString();
        }

        /// <summary>End of a session without feedback; shows no score.</summary>
        public void ShowComplete()
        {
            Layout(answersShown: false, start: false, submit: false, next: false, cancel: true);
            cancelButton.GetComponentInChildren<Text>().text = "Close";
            title.text = "Session complete";
            body.text = "Thank you.";
        }

        void Layout(bool answersShown, bool start, bool submit, bool next, bool cancel)
        {
            foreach (var answer in answers)
                answer.gameObject.SetActive(answersShown);
            foreach (var button in startButtons)
                button.gameObject.SetActive(start);
            if (codeField != null) codeField.gameObject.SetActive(start);
            if (switchButton != null) switchButton.gameObject.SetActive(start);
            if (playButton != null) playButton.gameObject.SetActive(false);
            submitButton.gameObject.SetActive(submit);
            nextButton.gameObject.SetActive(next);
            cancelButton.gameObject.SetActive(cancel && CancelAllowed);
            if (cancel) cancelButton.GetComponentInChildren<Text>().text = "Cancel quiz";
        }

        static void Paint(Button button, bool chosen)
        {
            var colors = button.colors;
            colors.normalColor = chosen ? Selected : Normal;
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
        }

        static string Name(ClipLabel label) => label == ClipLabel.Both ? "Both crackle and wheeze" : label.ToString();

        internal void Configure(string idle, Text titleText, Text bodyText, InputField code, Button[] answerButtons, Button[] starts,
            Button other, Button play, Button submit, Button next, Button cancel)
        {
            idleTitle = idle;
            codeField = code;
            switchButton = other;
            playButton = play;
            title = titleText;
            body = bodyText;
            answers = answerButtons;
            startButtons = starts;
            submitButton = submit;
            nextButton = next;
            cancelButton = cancel;
        }
    }
}

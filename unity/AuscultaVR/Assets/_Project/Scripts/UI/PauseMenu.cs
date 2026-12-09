using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>
    /// Esc opens a pause screen over the scene. During a study run it offers Resume and End run
    /// (with a confirmation); otherwise Resume and Back to menu. While it is open, sound is paused
    /// and the scene's controls are disabled. It reports what was chosen and holds no run rules.
    /// </summary>
    public sealed class PauseMenu : MonoBehaviour
    {
        [SerializeField] GameObject overlay;
        [SerializeField] Text title;
        [SerializeField] Text body;
        [SerializeField] Button resumeButton;
        [SerializeField] Button leaveButton;
        [SerializeField] Button confirmButton;
        [SerializeField] Button backButton;
        [Tooltip("Scene controls switched off while paused, e.g. the stethoscope and camera.")]
        [SerializeField] Behaviour[] disableWhilePaused = Array.Empty<Behaviour>();

        readonly Stopwatch clock = new Stopwatch();
        bool[] wasEnabled = Array.Empty<bool>();
        InputAction pauseAction;
        bool covered;

        /// <summary>True during a study run: leaving ends the run and needs confirming.</summary>
        public bool RunMode { get; set; }

        public bool IsPaused { get; private set; }

        /// <summary>Raised on resume with how long the pause lasted, in milliseconds.</summary>
        public event Action<long> Resumed;

        /// <summary>Raised when the user confirms leaving: End run, or Back to menu.</summary>
        public event Action LeaveRequested;

        void Awake()
        {
            pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            resumeButton.onClick.AddListener(Resume);
            leaveButton.onClick.AddListener(() =>
            {
                if (RunMode) ShowConfirm();
                else Leave();
            });
            confirmButton.onClick.AddListener(Leave);
            backButton.onClick.AddListener(ShowMain);
            overlay.SetActive(false);
        }

        void OnEnable()
        {
            pauseAction.performed += OnPausePressed;
            pauseAction.Enable();
        }

        void OnDisable()
        {
            pauseAction.performed -= OnPausePressed;
            pauseAction.Disable();
            if (IsPaused || covered) Release();
        }

        void OnDestroy() => pauseAction?.Dispose();

        void OnPausePressed(InputAction.CallbackContext _)
        {
            if (covered) return;
            if (IsPaused) Resume();
            else Pause();
        }

        public void Pause()
        {
            if (IsPaused || covered) return;
            IsPaused = true;
            clock.Restart();
            Hold();
            ShowMain();
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            clock.Stop();
            Release();
            Resumed?.Invoke(clock.ElapsedMilliseconds);
        }

        /// <summary>Hides the scene behind a plain message, e.g. while the next scene loads. Cannot be undone.</summary>
        public void Cover(string message)
        {
            if (IsPaused) Resume();
            covered = true;
            Hold();
            Show(message, "", main: false, confirm: false);
        }

        void Leave()
        {
            Resume();
            LeaveRequested?.Invoke();
        }

        void ShowMain()
        {
            Show("Paused", RunMode ? "The current question is waiting. Resume to carry on." : "",
                main: true, confirm: false);
            leaveButton.GetComponentInChildren<Text>().text = RunMode ? "End run" : "Back to menu";
        }

        void ShowConfirm()
        {
            Show("End this run?", "The part in progress will not be saved as complete. " +
                "If the run is resumed later with the same code, that part starts again from the beginning.",
                main: false, confirm: true);
        }

        void Show(string heading, string text, bool main, bool confirm)
        {
            overlay.SetActive(true);
            title.text = heading;
            body.text = text;
            body.gameObject.SetActive(text.Length > 0);
            resumeButton.gameObject.SetActive(main);
            leaveButton.gameObject.SetActive(main);
            confirmButton.gameObject.SetActive(confirm);
            backButton.gameObject.SetActive(confirm);
        }

        void Hold()
        {
            AudioListener.pause = true;
            wasEnabled = new bool[disableWhilePaused.Length];
            for (int i = 0; i < disableWhilePaused.Length; i++)
            {
                var behaviour = disableWhilePaused[i];
                if (behaviour == null) continue;
                wasEnabled[i] = behaviour.enabled;
                behaviour.enabled = false;
            }
        }

        void Release()
        {
            AudioListener.pause = false;
            if (covered) return;
            overlay.SetActive(false);
            for (int i = 0; i < disableWhilePaused.Length && i < wasEnabled.Length; i++)
                if (disableWhilePaused[i] != null && wasEnabled[i])
                    disableWhilePaused[i].enabled = true;
        }

        internal void Configure(GameObject overlayRoot, Text titleText, Text bodyText, Button resume, Button leave,
            Button confirm, Button back, Behaviour[] controls)
        {
            overlay = overlayRoot;
            title = titleText;
            body = bodyText;
            resumeButton = resume;
            leaveButton = leave;
            confirmButton = confirm;
            backButton = back;
            disableWhilePaused = controls ?? Array.Empty<Behaviour>();
        }
    }
}

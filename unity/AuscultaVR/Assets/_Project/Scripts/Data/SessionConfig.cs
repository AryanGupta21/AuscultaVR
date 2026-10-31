using System;
using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Data
{
    /// <summary>Experimental condition. <c>Positioned3D</c> is the desktop 3D trainer (no VR for now).</summary>
    public enum StudyCondition
    {
        Positioned3D = 0,
        AudioOnly = 1,
    }

    public enum SessionType
    {
        Training = 0,
        PreTest = 1,
        PostTest = 2,
    }

    public enum ClipSelectionMode
    {
        /// <summary>Independent random pick each time.</summary>
        Random = 0,
        /// <summary>Shuffle the pool and play each clip once before reshuffling.</summary>
        ShuffledNoRepeat = 1,
    }

    [Serializable]
    public sealed class QuizSettings
    {
        [Min(1)] public int questionCount = 12;
        [Tooltip("Draw the same number of questions per label where the pool allows.")]
        public bool balanceByLabel = true;
        [Tooltip("Show correct/incorrect after each answer. Usually off for pre/post tests.")]
        public bool showFeedback = true;
        [Tooltip("Extra plays allowed per question; 0 = play once.")]
        [Min(0)] public int maxReplaysPerQuestion = 2;
    }

    [Serializable]
    public sealed class ClipSelectionSettings
    {
        public ClipSelectionMode mode = ClipSelectionMode.ShuffledNoRepeat;
        [Tooltip("Use the seed below so a session's clip order can be reproduced.")]
        public bool useFixedSeed;
        public int seed;
        public bool avoidImmediateRepeat = true;
    }

    [Serializable]
    public sealed class PlaybackSettings
    {
        [Range(0f, 1f)] public float volume = 1f;
        [Min(0f)] public float fadeInSeconds = 0.03f;
        [Min(0f)] public float fadeOutSeconds = 0.2f;
    }

    [Serializable]
    public sealed class ContactSettings
    {
        [Tooltip("Seconds the stethoscope must stay on a zone before its clip starts.")]
        [Min(0f)] public float settleSeconds = 0.2f;
        [Tooltip("Returning to the zone just left within this time skips the settle wait.")]
        [Min(0f)] public float reentryGraceSeconds = 0.5f;
        [Min(0f)] public float feedbackSeconds = 0.15f;
        [Range(0f, 1f)] public float feedbackStrength = 0.4f;
    }

    /// <summary>
    /// Configuration of one training or assessment session. Authored by people; interaction code
    /// reads it but never changes it.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Session Config", fileName = "SessionConfig")]
    public sealed class SessionConfig : ScriptableObject
    {
        [Tooltip("Stable id written to session logs, e.g. \"training-3d-v1\".")]
        [SerializeField] string configId = "";
        [SerializeField] StudyCondition condition = StudyCondition.Positioned3D;
        [SerializeField] SessionType sessionType = SessionType.Training;
        [Tooltip("Name on the panel's start button.")]
        [SerializeField] string displayName = "";
        [SerializeField] ClipLibrarySO library;
        [Tooltip("Study group of clips this session may use. Empty means the whole library.")]
        [SerializeField] ClipPoolSO pool;
        [SerializeField] QuizSettings quiz = new QuizSettings();
        [SerializeField] ClipSelectionSettings selection = new ClipSelectionSettings();
        [SerializeField] PlaybackSettings playback = new PlaybackSettings();
        [SerializeField] ContactSettings contact = new ContactSettings();
        [Tooltip("Show rings at the zones. Assessment sessions can hide them.")]
        [SerializeField] bool showZoneMarkers = true;

        public string ConfigId => configId;
        public StudyCondition Condition => condition;
        public SessionType SessionType => sessionType;
        public string DisplayName => displayName;
        public ClipLibrarySO Library => library;
        public ClipPoolSO Pool => pool;

        /// <summary>Usable clips this session may use.</summary>
        public IEnumerable<ClipEntry> Clips
        {
            get
            {
                if (library == null) yield break;
                foreach (var clip in library.Usable)
                    if (pool == null || pool.Contains(clip))
                        yield return clip;
            }
        }

        /// <summary>Usable clips this session may use at <paramref name="zone"/>.</summary>
        public IEnumerable<ClipEntry> ClipsFor(AuscultationZoneSO zone)
        {
            foreach (var clip in Clips)
                if (clip.Zone == zone)
                    yield return clip;
        }
        public QuizSettings Quiz => quiz;
        public ClipSelectionSettings Selection => selection;
        public PlaybackSettings Playback => playback;
        public ContactSettings Contact => contact;
        public bool ShowZoneMarkers => showZoneMarkers;

        /// <summary>Lists configuration problems; empty when valid.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(configId)) problems.Add("config id is empty");
            if (library == null) problems.Add("no clip library assigned");
            if (quiz == null || selection == null || playback == null || contact == null)
            {
                problems.Add("settings block missing");
                return problems;
            }
            if (quiz.questionCount < 1) problems.Add("question count must be at least 1");
            if (quiz.maxReplaysPerQuestion < 0) problems.Add("max replays cannot be negative");
            if (playback.volume < 0f || playback.volume > 1f) problems.Add("volume must be between 0 and 1");
            if (playback.fadeInSeconds < 0f || playback.fadeOutSeconds < 0f) problems.Add("fade times cannot be negative");
            if (contact.settleSeconds < 0f || contact.reentryGraceSeconds < 0f || contact.feedbackSeconds < 0f)
                problems.Add("contact times cannot be negative");
            if (library != null && !HasAnyUsable()) problems.Add("clip library has no usable clips");
            return problems;
        }

        bool HasAnyUsable()
        {
            foreach (var _ in Clips)
                return true;
            return false;
        }

        internal void SetStudy(string id, string buttonName, StudyCondition studyCondition, SessionType type,
            ClipLibrarySO lib, ClipPoolSO clipPool, int questionCount, bool showFeedback)
        {
            configId = id;
            displayName = buttonName;
            condition = studyCondition;
            sessionType = type;
            library = lib;
            pool = clipPool;
            quiz.questionCount = questionCount;
            quiz.showFeedback = showFeedback;
        }

        internal void SetForTests(string id, ClipLibrarySO lib)
        {
            configId = id;
            library = lib;
        }
    }
}

using System;
using System.Collections.Generic;
using AuscultaVR.Audio;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AuscultaVR.Core
{
    /// <summary>
    /// Connects stethoscope contact to playback: tip events go through the contact rules, and a
    /// started contact picks the zone's clip, plays it at the zone and signals feedback. Each zone
    /// keeps its clip until a new patient is requested, so re-touching a zone repeats its sound.
    /// </summary>
    public sealed class TrainerController : MonoBehaviour, IQuizStage
    {
        [SerializeField] SessionConfig config;
        [SerializeField] StethoscopeTip tip;
        [SerializeField] ZoneAudioPlayer audioPlayer;
        [SerializeField] ContactLabel label;
        [Tooltip("Object whose IContactFeedback components fire on contact.")]
        [SerializeField] GameObject feedbackRoot;
        [SerializeField] ZoneTrigger[] zones = Array.Empty<ZoneTrigger>();

        [Header("Input")]
        [SerializeField] InputActionReference newPatient;
        [SerializeField] InputActionReference toggleZones;

        [Header("Debug")]
        [SerializeField] bool logContacts;

        readonly Dictionary<AuscultationZoneSO, ClipEntry> assigned = new Dictionary<AuscultationZoneSO, ClipEntry>();
        readonly HashSet<AuscultationZoneSO> warned = new HashSet<AuscultationZoneSO>();
        readonly List<ClipEntry> pool = new List<ClipEntry>();

        ZoneContactTracker<ZoneTrigger> tracker;
        IClipSelector selector;
        IContactFeedback[] feedback = Array.Empty<IContactFeedback>();
        IListeningOverride listeningOverride;
        bool markersVisible;
        Action<InputAction.CallbackContext> onNewPatient, onToggleZones;

        /// <summary>Raised when a clip starts at a zone; the session logger will subscribe.</summary>
        public event Action<AuscultationZoneSO, ClipEntry> ContactStarted;

        /// <summary>Raised when contact with a zone ends.</summary>
        public event Action<AuscultationZoneSO> ContactEnded;

        /// <summary>The zone being listened to, or null.</summary>
        public ZoneTrigger ActiveZone => tracker?.Active;

        /// <summary>True outside quizzes and sessions. Anatomy and waveforms are shown only then.</summary>
        public bool IsFreeListening => listeningOverride == null;

        void Awake()
        {
            if (config == null || tip == null || audioPlayer == null)
            {
                Debug.LogError("TrainerController: config, tip and audio player must be assigned.", this);
                enabled = false;
                return;
            }
            foreach (var problem in config.Validate())
                Debug.LogWarning($"TrainerController: session config: {problem}", config);

            tracker = new ZoneContactTracker<ZoneTrigger>(config.Contact.settleSeconds, config.Contact.reentryGraceSeconds);
            selector = new SeededClipSelector(config.Selection);
            audioPlayer.SetFades(config.Playback.fadeInSeconds, config.Playback.fadeOutSeconds);
            if (feedbackRoot != null)
                feedback = feedbackRoot.GetComponentsInChildren<IContactFeedback>(true);

            onNewPatient = _ => NewPatient();
            onToggleZones = _ =>
            {
                if (listeningOverride == null) SetMarkersVisible(!markersVisible);
            };
            SetMarkersVisible(config.ShowZoneMarkers);
        }

        void OnEnable()
        {
            tip.ZoneEntered += OnZoneEntered;
            tip.ZoneExited += OnZoneExited;
            tracker.ContactStarted += OnContactStarted;
            tracker.ContactEnded += OnContactEnded;
            Subscribe(newPatient, onNewPatient);
            Subscribe(toggleZones, onToggleZones);
        }

        void OnDisable()
        {
            if (tracker == null) return;
            tip.ZoneEntered -= OnZoneEntered;
            tip.ZoneExited -= OnZoneExited;
            tracker.ContactStarted -= OnContactStarted;
            tracker.ContactEnded -= OnContactEnded;
            if (newPatient != null) newPatient.action.performed -= onNewPatient;
            if (toggleZones != null) toggleZones.action.performed -= onToggleZones;
        }

        void Update() => tracker.Tick(Time.unscaledTime);

        /// <summary>Forgets every zone's clip; the zone under the stethoscope changes at once.</summary>
        public void NewPatient()
        {
            if (listeningOverride != null) return;
            assigned.Clear();
            if (tracker.Active != null) StartListening(tracker.Active);
        }

        /// <summary>Puts a quiz in charge of what zones play.</summary>
        public void Begin(IListeningOverride quiz) => listeningOverride = quiz;

        /// <summary>Shows only the question's ring and applies it to the zone under the stethoscope.</summary>
        public void ShowQuestion(ClipEntry clip)
        {
            ShowOnlyMarker(clip.Zone);
            Refresh();
        }

        /// <summary>Returns to free listening.</summary>
        public void End()
        {
            listeningOverride = null;
            SetMarkersVisible(markersVisible);
            Refresh();
        }

        /// <summary>Re-applies the current rules to the zone under the stethoscope.</summary>
        public void Refresh()
        {
            if (tracker.Active != null)
                StartListening(tracker.Active);
            else if (label != null)
                label.Clear();
        }

        /// <summary>Shows the ring of one zone and hides the others.</summary>
        public void ShowOnlyMarker(AuscultationZoneSO asset)
        {
            foreach (var zone in zones)
                if (zone != null) zone.SetMarkerVisible(zone.Zone == asset);
        }

        public void SetMarkersVisible(bool visible)
        {
            markersVisible = visible;
            foreach (var zone in zones)
                if (zone != null) zone.SetMarkerVisible(visible);
        }

        void OnZoneEntered(ZoneTrigger zone)
        {
            if (zone.Zone == null)
            {
                Debug.LogWarning("TrainerController: zone trigger has no zone asset.", zone);
                return;
            }
            tracker.Enter(zone, Time.unscaledTime);
        }

        void OnZoneExited(ZoneTrigger zone) => tracker.Exit(zone, Time.unscaledTime);

        void OnContactStarted(ZoneTrigger zone)
        {
            StartListening(zone);
            foreach (var signal in feedback)
                signal.Pulse(config.Contact.feedbackSeconds, config.Contact.feedbackStrength);
        }

        void StartListening(ZoneTrigger zone)
        {
            var asset = zone.Zone;
            if (listeningOverride != null)
            {
                var decision = listeningOverride.Decide(zone);
                if (decision.Clip != null)
                    Play(zone, decision.Clip, decision.Loop);
                else
                {
                    audioPlayer.Stop();
                    if (label != null) label.Show(decision.Message ?? "");
                }
                return;
            }

            var clip = ClipFor(asset);
            if (clip == null)
            {
                audioPlayer.Stop();
                if (label != null) label.Show("No recording for this position");
                if (warned.Add(asset))
                    Debug.LogWarning($"TrainerController: no usable clip for '{asset.PositionId}'.", asset);
                return;
            }

            Play(zone, clip, true);
        }

        void Play(ZoneTrigger zone, ClipEntry clip, bool loop)
        {
            var asset = zone.Zone;
            audioPlayer.Play(clip.AudioClip, zone.SoundPosition, config.Playback.volume * asset.VolumeTrim, loop);
            if (label != null) label.Show(asset.DisplayName);
            if (logContacts) Debug.Log($"Contact: {asset.PositionId} plays {clip.ClipId}", this);
            ContactStarted?.Invoke(asset, clip);
        }

        void OnContactEnded(ZoneTrigger zone)
        {
            audioPlayer.Stop();
            if (label != null) label.Clear();
            ContactEnded?.Invoke(zone.Zone);
        }

        ClipEntry ClipFor(AuscultationZoneSO zone)
        {
            if (assigned.TryGetValue(zone, out var clip) && clip != null && clip.IsUsable)
                return clip;

            pool.Clear();
            pool.AddRange(config.ClipsFor(zone));
            clip = selector.Next(zone.PositionId, pool);
            if (clip != null) assigned[zone] = clip;
            return clip;
        }

        static void Subscribe(InputActionReference reference, Action<InputAction.CallbackContext> handler)
        {
            if (reference == null) return;
            reference.action.performed += handler;
            reference.action.Enable();
        }

        internal void Configure(SessionConfig session, StethoscopeTip stethoscopeTip, ZoneAudioPlayer player,
            ContactLabel contactLabel, GameObject feedbackObject, ZoneTrigger[] zoneTriggers,
            InputActionReference newPatientAction, InputActionReference toggleZonesAction)
        {
            config = session;
            tip = stethoscopeTip;
            audioPlayer = player;
            label = contactLabel;
            feedbackRoot = feedbackObject;
            zones = zoneTriggers;
            newPatient = newPatientAction;
            toggleZones = toggleZonesAction;
        }
    }
}

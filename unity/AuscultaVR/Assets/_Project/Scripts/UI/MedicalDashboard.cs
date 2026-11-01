using System;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>
    /// The free-listening panels: lung anatomy, current sound, demonstrations and the feature bar. They
    /// close for any quiz or session, and the sound's label is never shown here.
    /// </summary>
    public sealed class MedicalDashboard : MonoBehaviour
    {
        [Serializable]
        public sealed class LungLayer
        {
            public string id;
            public RawImage image;
            public Color color = Color.white;
        }

        [SerializeField] TrainerController trainer;
        [SerializeField] ZoneAudioPlayer audioPlayer;
        [SerializeField] AnatomyMappingSO mapping;
        [SerializeField] GameObject[] freeListeningOnly = Array.Empty<GameObject>();
        [SerializeField] RectTransform topPanel;
        [SerializeField] LungLayer[] lungLayers = Array.Empty<LungLayer>();
        [SerializeField] Text region;
        [SerializeField] Text location;
        [SerializeField] Text playback;
        [SerializeField] Text elapsed;
        [SerializeField] Button[] demonstrations = Array.Empty<Button>();
        [SerializeField] Color highlight = new Color(0.32f, 0.82f, 0.92f);

        const string Idle = "Place the stethoscope on a listening point";

        bool showing;
        bool first = true;
        int lastSecond = -1;

        public bool IsShowing => showing;
        public RectTransform TopPanel => topPanel;
        public string Location => location != null ? location.text : "";
        public int DemonstrationCount => demonstrations.Length;
        public bool AnyDemonstrationEnabled => Array.Exists(demonstrations, b => b != null && b.interactable);

        void OnEnable()
        {
            if (trainer == null) return;
            trainer.ContactStarted += OnContactStarted;
            trainer.ContactEnded += OnContactEnded;
        }

        void OnDisable()
        {
            if (trainer == null) return;
            trainer.ContactStarted -= OnContactStarted;
            trainer.ContactEnded -= OnContactEnded;
        }

        void Start() => Clear();

        void Update()
        {
            bool free = trainer != null && trainer.IsFreeListening;
            if (first || free != showing)
            {
                first = false;
                showing = free;
                foreach (var part in freeListeningOnly)
                    if (part != null) part.SetActive(free);
                if (!free) Clear();
            }
            if (showing) ShowPlayback();
        }

        void ShowPlayback()
        {
            var source = audioPlayer != null ? audioPlayer.ActiveSource : null;
            bool playing = source != null && source.clip != null;
            if (playback != null) playback.text = playing ? "Playing" : "Ready";
            int second = playing ? Mathf.FloorToInt(source.time) : -1;
            if (second == lastSecond) return;
            lastSecond = second;
            if (elapsed != null)
                elapsed.text = playing ? $"{second}s / {Mathf.CeilToInt(source.clip.length)}s" : "";
        }

        void OnContactStarted(AuscultationZoneSO zone, ClipEntry clip)
        {
            Clear();
            if (trainer == null || !trainer.IsFreeListening || zone == null) return;
            if (location != null) location.text = zone.DisplayName;
            if (mapping == null || !mapping.TryGet(zone, out var entry)) return;
            if (region != null) region.text = entry.regionName + " (approximate)";
            foreach (var layer in lungLayers)
                if (layer.image != null && Array.IndexOf(entry.structures, layer.id) >= 0)
                    layer.image.color = highlight;
        }

        void OnContactEnded(AuscultationZoneSO zone) => Clear();

        void Clear()
        {
            if (location != null) location.text = Idle;
            if (region != null) region.text = "";
            foreach (var layer in lungLayers)
                if (layer.image != null) layer.image.color = layer.color;
        }

        internal void Configure(TrainerController trainerController, ZoneAudioPlayer player, AnatomyMappingSO anatomy, GameObject[] panels,
            RectTransform top, LungLayer[] layers, Text regionText, Text locationText, Text playbackText, Text elapsedText, Button[] demos)
        {
            trainer = trainerController;
            audioPlayer = player;
            mapping = anatomy;
            freeListeningOnly = panels;
            topPanel = top;
            lungLayers = layers;
            region = regionText;
            location = locationText;
            playback = playbackText;
            elapsed = elapsedText;
            demonstrations = demos;
        }
    }
}

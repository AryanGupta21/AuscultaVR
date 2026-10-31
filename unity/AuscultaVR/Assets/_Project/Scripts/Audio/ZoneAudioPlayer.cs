using UnityEngine;

namespace AuscultaVR.Audio
{
    /// <summary>
    /// Plays one looping clip at a world position. Two AudioSources let the old clip fade out while
    /// the new one fades in. The listener is the AudioListener on the camera, so the sound changes
    /// with the view. This is Unity's stereo panning and distance rolloff, not binaural rendering.
    /// </summary>
    public sealed class ZoneAudioPlayer : MonoBehaviour
    {
        [Tooltip("Inside this distance the sound stays at full volume.")]
        [SerializeField, Min(0.01f)] float minDistance = 1.25f;
        [SerializeField, Min(0.02f)] float maxDistance = 6f;
        [Tooltip("Off gives ordinary 2D audio for the audio-only condition.")]
        [SerializeField] bool positioned = true;

        sealed class Voice
        {
            public AudioSource Source;
            public float Target;
            public float Rate;
            // A source can take a frame to report playing, so a clip ends only after it has begun.
            public bool Started;
        }

        readonly Voice[] voices = { new Voice(), new Voice() };
        int current;
        float fadeInSeconds = 0.03f;
        float fadeOutSeconds = 0.2f;

        /// <summary>The source playing the current clip, or null when stopped.</summary>
        public AudioSource ActiveSource => voices[current].Target > 0f ? voices[current].Source : null;

        /// <summary>Sources still making sound, including one fading out.</summary>
        public int AudibleSourceCount
        {
            get
            {
                int count = 0;
                foreach (var voice in voices)
                    if (voice.Source.isPlaying) count++;
                return count;
            }
        }

        void Awake()
        {
            for (int i = 0; i < voices.Length; i++)
                voices[i].Source = CreateSource("Voice " + i);
        }

        AudioSource CreateSource(string sourceName)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = positioned ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        public void SetFades(float fadeIn, float fadeOut)
        {
            fadeInSeconds = fadeIn;
            fadeOutSeconds = fadeOut;
        }

        /// <summary>Starts a clip at <paramref name="position"/>, fading out whatever was playing.</summary>
        public void Play(AudioClip clip, Vector3 position, float volume, bool loop = true)
        {
            if (clip == null) return;
            Stop();

            // The other voice may still be fading from an earlier switch; only one may fade at a time.
            current = 1 - current;
            var voice = voices[current];
            voice.Source.Stop();
            voice.Source.clip = clip;
            voice.Source.loop = loop;
            voice.Source.transform.position = position;
            voice.Source.volume = 0f;
            voice.Started = false;
            voice.Target = Mathf.Clamp01(volume);
            voice.Rate = RateFor(voice.Target, fadeInSeconds);
            voice.Source.Play();
        }

        /// <summary>Fades out the current clip.</summary>
        public void Stop()
        {
            var voice = voices[current];
            if (voice.Target <= 0f) return;
            voice.Rate = RateFor(voice.Source.volume, fadeOutSeconds);
            voice.Target = 0f;
        }

        void Update()
        {
            var active = voices[current];
            if (active.Source.isPlaying)
                active.Started = true;
            else if (active.Started && !active.Source.loop)
                active.Target = 0f;

            foreach (var voice in voices)
            {
                if (!voice.Source.isPlaying) continue;
                voice.Source.volume = Mathf.MoveTowards(voice.Source.volume, voice.Target, voice.Rate * Time.unscaledDeltaTime);
                if (voice.Target <= 0f && voice.Source.volume <= 0f)
                    voice.Source.Stop();
            }
        }

        internal void Configure(bool usePosition) => positioned = usePosition;

        static float RateFor(float change, float seconds)
        {
            return seconds > 0f ? change / seconds : float.MaxValue;
        }
    }
}

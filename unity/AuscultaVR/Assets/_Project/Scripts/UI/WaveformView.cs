using AuscultaVR.Audio;
using AuscultaVR.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>
    /// Draws the waveform of the playing recording from its real samples, with a playback cursor.
    /// Free listening only: a waveform can reveal a crackle or wheeze, so it never shows in a quiz.
    /// </summary>
    public sealed class WaveformView : MonoBehaviour
    {
        const int Width = 512;
        const int Height = 96;

        static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        static readonly Color32 Trace = new Color32(120, 205, 225, 255);

        [SerializeField] TrainerController trainer;
        [SerializeField] ZoneAudioPlayer audioPlayer;
        [SerializeField] RawImage image;
        [SerializeField] RectTransform cursor;

        Texture2D texture;
        AudioClip drawn;
        readonly Color32[] pixels = new Color32[Width * Height];

        /// <summary>True while a waveform is on screen.</summary>
        public bool IsShowing => image != null && image.enabled;

        void Awake()
        {
            texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            if (image != null) image.texture = texture;
            Show(false);
        }

        void OnDestroy() => Destroy(texture);

        void Update()
        {
            var source = trainer != null && trainer.IsFreeListening && audioPlayer != null ? audioPlayer.ActiveSource : null;
            bool visible = source != null && source.clip != null;
            Show(visible);
            if (!visible) return;

            if (source.clip != drawn) Draw(source.clip);
            if (cursor != null)
            {
                float t = source.clip.length > 0f ? source.time / source.clip.length : 0f;
                cursor.anchorMin = new Vector2(t, 0f);
                cursor.anchorMax = new Vector2(t, 1f);
                cursor.anchoredPosition = Vector2.zero;
            }
        }

        void Show(bool visible)
        {
            if (image != null) image.enabled = visible;
            if (cursor != null) cursor.gameObject.SetActive(visible);
        }

        void Draw(AudioClip clip)
        {
            drawn = clip;
            var samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Clear;

            // The clips are normalized quietly, so scale the trace to its own peak for display only.
            float peak = 0.0001f;
            foreach (var sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
            int perColumn = Mathf.Max(1, samples.Length / Width);
            for (int x = 0; x < Width; x++)
            {
                float low = 0f, high = 0f;
                int start = x * samples.Length / Width;
                for (int i = start; i < Mathf.Min(start + perColumn, samples.Length); i++)
                {
                    low = Mathf.Min(low, samples[i]);
                    high = Mathf.Max(high, samples[i]);
                }
                int bottom = Mathf.Clamp(Mathf.RoundToInt((low / peak * 0.5f + 0.5f) * (Height - 1)), 0, Height - 1);
                int top = Mathf.Clamp(Mathf.RoundToInt((high / peak * 0.5f + 0.5f) * (Height - 1)), 0, Height - 1);
                for (int y = bottom; y <= top; y++) pixels[y * Width + x] = Trace;
            }
            texture.SetPixels32(pixels);
            texture.Apply();
        }

        internal void Configure(TrainerController trainerController, ZoneAudioPlayer player, RawImage target, RectTransform playhead)
        {
            trainer = trainerController;
            audioPlayer = player;
            image = target;
            cursor = playhead;
        }
    }
}

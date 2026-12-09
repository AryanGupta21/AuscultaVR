using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>
    /// A steady tone at the clips' loudness target (RMS −24 dBFS, docs/dataset-and-audio.md), so the
    /// researcher can set the headphone volume before a run without playing any study recording.
    /// </summary>
    public static class LevelCheckTone
    {
        public const int SampleRate = 16000;
        public const float Frequency = 500f;
        public const float Seconds = 3f;
        public const float RmsDbfs = -24f;
        const float FadeSeconds = 0.03f;

        public static float[] Samples()
        {
            int count = (int)(SampleRate * Seconds);
            int fade = (int)(SampleRate * FadeSeconds);
            // A sine's RMS is its peak over √2.
            float peak = Mathf.Pow(10f, RmsDbfs / 20f) * Mathf.Sqrt(2f);
            var samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                float gain = Mathf.Min(1f, Mathf.Min(i, count - 1 - i) / (float)fade);
                samples[i] = peak * gain * Mathf.Sin(2f * Mathf.PI * Frequency * i / SampleRate);
            }
            return samples;
        }

        public static AudioClip Create()
        {
            var samples = Samples();
            var clip = AudioClip.Create("LevelCheckTone", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}

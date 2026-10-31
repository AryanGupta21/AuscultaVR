using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Import settings for lung-sound clips: mono, uncompressed PCM at the file's own rate (16 kHz),
    /// decompressed on load. PCM avoids codec artefacts on crackles; 55 short clips are ~12 MB.
    /// </summary>
    static class ClipAudioSettings
    {
        /// <summary>Applies the settings; returns true if the importer had to change.</summary>
        public static bool Apply(AudioImporter importer)
        {
            bool changed = false;
            if (!importer.forceToMono)
            {
                importer.forceToMono = true;
                changed = true;
            }
            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                changed = true;
            }

            var s = importer.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad
                || s.compressionFormat != AudioCompressionFormat.PCM
                || s.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                || !s.preloadAudioData)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.PCM;
                s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                s.preloadAudioData = true;
                importer.defaultSampleSettings = s;
                changed = true;
            }
            return changed;
        }

        public static bool Matches(AudioImporter importer)
        {
            var s = importer.defaultSampleSettings;
            return importer.forceToMono
                   && s.loadType == AudioClipLoadType.DecompressOnLoad
                   && s.compressionFormat == AudioCompressionFormat.PCM
                   && s.sampleRateSetting == AudioSampleRateSetting.PreserveSampleRate
                   && s.preloadAudioData;
        }
    }
}

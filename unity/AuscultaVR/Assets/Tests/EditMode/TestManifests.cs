using System;
using System.IO;
using AuscultaVR.Data;
using AuscultaVR.Editor;
using UnityEngine;

namespace AuscultaVR.Tests
{
    /// <summary>Synthetic manifests and WAVs (subject ids 9xx, never real ICBHI data).</summary>
    static class TestManifests
    {
        public const int SampleRate = 16000;
        public const float Duration = 0.5f;

        public static ClipManifest Valid()
        {
            return new ClipManifest
            {
                schema_version = 1,
                audio_root = "clips",
                labels = new[] { "normal", "crackle", "wheeze", "both" },
                positions = new[]
                {
                    new ManifestPosition { id = "anterior-left", icbhi_code = "Al", name = "Anterior chest, left" },
                    new ManifestPosition { id = "posterior-right", icbhi_code = "Pr", name = "Posterior chest, right" },
                },
                clips = new[]
                {
                    Clip("icbhi-901-1b1-Al-000000", "normal", "anterior-left", "901"),
                    Clip("icbhi-902-1b1-Al-001000", "crackle", "anterior-left", "902"),
                    Clip("icbhi-903-1b1-Pr-002000", "wheeze", "posterior-right", "903"),
                },
            };
        }

        public static ManifestClip Clip(string id, string label, string position, string subject)
        {
            return new ManifestClip
            {
                id = id,
                file = id + ".wav",
                label = label,
                position = position,
                subject_id = subject,
                source_recording_id = subject + "_1b1_Al_sc_AKGC417L",
                source = new ManifestSource { device = "AKGC417L", start_s = 1f, end_s = 1f + Duration },
                audio = new ManifestAudio { sample_rate = SampleRate, channels = 1, duration_s = Duration },
            };
        }

        /// <summary>Writes the manifest and one WAV per clip under <paramref name="dir"/>.</summary>
        public static void WriteToDisk(ClipManifest m, string dir, bool writeWavs = true)
        {
            Directory.CreateDirectory(Path.Combine(dir, m.audio_root));
            File.WriteAllText(Path.Combine(dir, "clips_manifest.json"), JsonUtility.ToJson(m, true));
            if (!writeWavs) return;
            int i = 0;
            foreach (var c in m.clips)
                WriteWav(Path.Combine(dir, m.audio_root, c.file), 200f + 50f * i++, Duration);
        }

        /// <summary>16-bit mono PCM sine at 16 kHz.</summary>
        public static void WriteWav(string path, float hz, float seconds)
        {
            int n = (int)(SampleRate * seconds);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + n * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(SampleRate);
                w.Write(SampleRate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(n * 2);
                for (int k = 0; k < n; k++)
                    w.Write((short)(Math.Sin(2 * Math.PI * hz * k / SampleRate) * 8000));
            }
        }

        public static ClipEntry Entry(string id, ClipLabel label, AuscultationZoneSO zone, bool withAudio = true)
        {
            var entry = ScriptableObject.CreateInstance<ClipEntry>();
            entry.ApplyImport(new ClipEntry.ImportData
            {
                ClipId = id,
                Label = label,
                Zone = zone,
                AudioClip = withAudio ? AudioClip.Create(id, 1600, 1, SampleRate, false) : null,
                SubjectId = "901",
                SourceRecordingId = "901_1b1_Al_sc_AKGC417L",
                Device = "AKGC417L",
                SourceStartS = 0f,
                SourceEndS = 0.1f,
                DurationS = 0.1f,
            }, new System.Collections.Generic.List<string>());
            return entry;
        }

        public static AuscultationZoneSO Zone(string id)
        {
            var zone = ScriptableObject.CreateInstance<AuscultationZoneSO>();
            zone.ApplyImport(id, id, "Al", new System.Collections.Generic.List<string>());
            return zone;
        }
    }
}

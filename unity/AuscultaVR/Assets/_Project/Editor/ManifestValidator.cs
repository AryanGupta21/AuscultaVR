using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AuscultaVR.Data;

namespace AuscultaVR.Editor
{
    sealed class ValidationResult
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public bool IsValid => Errors.Count == 0;
    }

    /// <summary>
    /// Checks a parsed manifest before anything is written. Mirrors the main checks of
    /// tools/validate_dataset.py. Pure: no AssetDatabase access.
    /// </summary>
    static class ManifestValidator
    {
        public const int SupportedSchemaVersion = 1;
        static readonly Regex IdPattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]*$");

        /// <param name="clipsDir">Folder holding the WAVs; null skips the file-existence checks.</param>
        public static ValidationResult Validate(ClipManifest m, string clipsDir)
        {
            var r = new ValidationResult();
            if (m == null)
            {
                r.Errors.Add("manifest could not be parsed");
                return r;
            }
            if (m.schema_version != SupportedSchemaVersion)
                r.Errors.Add($"schema_version is {m.schema_version}, expected {SupportedSchemaVersion}");
            if (string.IsNullOrEmpty(m.audio_root) || !IsBareRelativeFolder(m.audio_root))
                r.Errors.Add($"audio_root must be a relative folder name inside the manifest folder, got '{m.audio_root}'");
            if (m.labels == null || !m.labels.SequenceEqual(ClipLabels.AllIds))
                r.Errors.Add($"labels must be exactly [{string.Join(", ", ClipLabels.AllIds)}]");

            var positionIds = new HashSet<string>();
            if (m.positions == null || m.positions.Length == 0)
                r.Errors.Add("positions table is empty");
            else
            {
                for (int i = 0; i < m.positions.Length; i++)
                {
                    var p = m.positions[i];
                    string where = $"positions[{i}]";
                    if (p == null || string.IsNullOrEmpty(p.id)) { r.Errors.Add($"{where}: missing id"); continue; }
                    if (!positionIds.Add(p.id)) r.Errors.Add($"{where}: duplicate position id '{p.id}'");
                    if (string.IsNullOrEmpty(p.name)) r.Errors.Add($"{where} ({p.id}): missing name");
                }
            }

            if (m.clips == null || m.clips.Length == 0)
            {
                r.Warnings.Add("manifest has no clips");
                return r;
            }

            var ids = new HashSet<string>();
            var files = new HashSet<string>();
            var positionsUsed = new HashSet<string>();
            string dirFull = clipsDir != null ? Path.GetFullPath(clipsDir) : null;
            for (int i = 0; i < m.clips.Length; i++)
            {
                var c = m.clips[i];
                if (c == null) { r.Errors.Add($"clips[{i}]: empty entry"); continue; }
                string where = $"clips[{i}] ({c.id})";

                if (string.IsNullOrEmpty(c.id) || !IdPattern.IsMatch(c.id)) r.Errors.Add($"{where}: invalid id");
                else if (!ids.Add(c.id)) r.Errors.Add($"{where}: duplicate id");

                bool fileOk = IsBareWavName(c.file);
                if (!fileOk) r.Errors.Add($"{where}: file must be a bare .wav file name, got '{c.file}'");
                else if (!files.Add(c.file)) r.Errors.Add($"{where}: file '{c.file}' is used by more than one clip");

                if (!ClipLabels.TryParse(c.label, out _)) r.Errors.Add($"{where}: invalid label '{c.label}'");
                if (string.IsNullOrEmpty(c.position) || !positionIds.Contains(c.position))
                    r.Errors.Add($"{where}: position '{c.position}' is not in the positions table");
                else positionsUsed.Add(c.position);

                foreach (var word in ClipLabels.AllIds)
                {
                    if ((c.id ?? "").ToLowerInvariant().Contains(word) || (c.file ?? "").ToLowerInvariant().Contains(word))
                        r.Errors.Add($"{where}: id/file contains the label word '{word}', which would reveal the answer");
                }

                if (string.IsNullOrEmpty(c.subject_id)) r.Errors.Add($"{where}: missing subject_id");
                if (string.IsNullOrEmpty(c.source_recording_id)) r.Errors.Add($"{where}: missing source_recording_id");
                if (c.source == null) r.Errors.Add($"{where}: missing source block");
                else if (c.source.end_s <= c.source.start_s || c.source.start_s < 0f)
                    r.Errors.Add($"{where}: invalid source window {c.source.start_s}–{c.source.end_s} s");
                if (c.audio == null) r.Errors.Add($"{where}: missing audio block");
                else
                {
                    if (c.audio.channels != 1) r.Errors.Add($"{where}: expected mono, manifest says {c.audio.channels} channels");
                    if (c.audio.sample_rate <= 0) r.Errors.Add($"{where}: invalid sample rate {c.audio.sample_rate}");
                    if (c.audio.duration_s <= 0f) r.Errors.Add($"{where}: invalid duration {c.audio.duration_s}");
                }

                if (dirFull != null && fileOk)
                {
                    string full = Path.GetFullPath(Path.Combine(dirFull, c.file));
                    if (!full.StartsWith(dirFull + Path.DirectorySeparatorChar))
                        r.Errors.Add($"{where}: file resolves outside the clips folder");
                    else if (!File.Exists(full))
                        r.Errors.Add($"{where}: audio file not found: {full}");
                }
            }

            foreach (var id in positionIds)
                if (!positionsUsed.Contains(id))
                    r.Warnings.Add($"position '{id}' has no clips");
            return r;
        }

        static bool IsBareWavName(string file)
        {
            return !string.IsNullOrEmpty(file)
                   && file.EndsWith(".wav")
                   && file.IndexOfAny(new[] { '/', '\\', ':' }) < 0
                   && file != ".wav"
                   && !file.StartsWith("..");
        }

        static bool IsBareRelativeFolder(string folder)
        {
            return !Path.IsPathRooted(folder)
                   && folder.IndexOfAny(new[] { '/', '\\', ':' }) < 0
                   && folder != "." && folder != "..";
        }
    }
}

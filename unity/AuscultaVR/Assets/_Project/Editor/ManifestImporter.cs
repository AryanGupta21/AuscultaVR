using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AuscultaVR.Data;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>Outcome of a validation or import run.</summary>
    public sealed class ImportReport
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Changes = new List<string>();
        /// <summary>True when validation failed and nothing was written.</summary>
        public bool Aborted;
        public int ClipsCreated, ClipsUpdated, ClipsUnchanged, ClipsMarkedStale;
        public int ZonesCreated, ZonesUpdated, ZonesUnchanged;
        public int AudioCopied, AudioUnchanged, AudioSettingsFixed;

        public bool Success => !Aborted && Errors.Count == 0;

        public string Summary()
        {
            var sb = new StringBuilder();
            if (Aborted)
                sb.AppendLine("Import aborted: the manifest is invalid. Nothing was written.");
            else
            {
                sb.AppendLine(Errors.Count == 0 ? "Import finished." : $"Import finished with {Errors.Count} problem(s).");
                sb.AppendLine($"Clips: {ClipsCreated} created, {ClipsUpdated} updated, {ClipsUnchanged} unchanged, {ClipsMarkedStale} marked stale.");
                sb.AppendLine($"Zones: {ZonesCreated} created, {ZonesUpdated} updated, {ZonesUnchanged} unchanged.");
                sb.AppendLine($"Audio: {AudioCopied} copied, {AudioUnchanged} unchanged, {AudioSettingsFixed} import settings fixed.");
            }
            AppendList(sb, "Errors", Errors);
            AppendList(sb, "Warnings", Warnings);
            AppendList(sb, "Changed fields", Changes);
            return sb.ToString().TrimEnd();
        }

        static void AppendList(StringBuilder sb, string title, List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine($"{title} ({items.Count}):");
            foreach (var item in items)
                sb.AppendLine("  - " + item);
        }
    }

    /// <summary>
    /// Editor-only: reads clips_manifest.json, copies the processed WAVs into the project and
    /// creates or updates the ClipEntry, AuscultationZoneSO and ClipLibrarySO assets.
    /// Assets are matched by id, so re-importing never duplicates them. Only importer-owned fields
    /// are written; authored fields are left alone. Clips that left the manifest are marked stale,
    /// never deleted.
    /// </summary>
    public static class ManifestImporter
    {
        const string SplitFile = "study_split.json";

        const string MenuRoot = "AuscultaVR/";
        const string DialogTitle = "AuscultaVR Clip Import";
        const float DurationTolerance = 0.002f;

        [MenuItem(MenuRoot + "Validate Clip Manifest")]
        static void ValidateMenu()
        {
            var report = ValidateOnly(LoadOrCreateSettings());
            Log(report);
            EditorUtility.DisplayDialog(DialogTitle, Truncate(report.Summary()), "OK");
        }

        [MenuItem(MenuRoot + "Import Clips from Manifest")]
        static void ImportMenu()
        {
            var report = Import(LoadOrCreateSettings());
            Log(report);
            EditorUtility.DisplayDialog(DialogTitle, Truncate(report.Summary()), "OK");
        }

        /// <summary>Batch-mode entry: <c>-executeMethod AuscultaVR.Editor.ManifestImporter.ImportFromCommandLine</c>.</summary>
        public static void ImportFromCommandLine()
        {
            var report = Import(LoadOrCreateSettings());
            Log(report);
            if (Application.isBatchMode)
                EditorApplication.Exit(report.Success ? 0 : 1);
        }

        public static ImportReport ValidateOnly(ManifestImportSettings settings)
        {
            var report = new ImportReport();
            Load(settings, report, out _, out _);
            report.Aborted = report.Errors.Count > 0;
            return report;
        }

        public static ImportReport Import(ManifestImportSettings settings)
        {
            var report = new ImportReport();
            if (!Load(settings, report, out var manifest, out var clipsDir))
            {
                report.Aborted = true;
                return report;
            }

            var existingZones = Index<AuscultationZoneSO>(settings.ZonesFolder, z => z.PositionId, report);
            var existingClips = Index<ClipEntry>(settings.ClipsFolder, c => c.ClipId, report);
            if (report.Errors.Count > 0)
            {
                report.Aborted = true;
                return report;
            }

            EnsureFolder(settings.AudioFolder);
            EnsureFolder(settings.ClipsFolder);
            EnsureFolder(settings.ZonesFolder);
            EnsureFolder(Path.GetDirectoryName(settings.LibraryPath)?.Replace('\\', '/'));

            CopyAudio(manifest, clipsDir, settings.AudioFolder, report);

            var zones = new List<AuscultationZoneSO>();
            var zonesById = new Dictionary<string, AuscultationZoneSO>();
            foreach (var p in manifest.positions)
            {
                var changed = new List<string>();
                var zone = GetOrCreate(existingZones, p.id, $"{settings.ZonesFolder}/Zone_{p.id}.asset",
                    z => z.ApplyImport(p.id, p.name, p.icbhi_code, changed), out bool created);
                if (!created) Record(report.Changes, $"zone {p.id}", changed);
                if (created) report.ZonesCreated++;
                else if (changed.Count > 0) report.ZonesUpdated++;
                else report.ZonesUnchanged++;
                zones.Add(zone);
                zonesById[p.id] = zone;
            }
            foreach (var id in existingZones.Keys)
                if (!zonesById.ContainsKey(id))
                    report.Warnings.Add($"zone '{id}' is not in the manifest; left unchanged");

            var clips = new List<ClipEntry>();
            var manifestIds = new HashSet<string>();
            foreach (var c in manifest.clips.OrderBy(c => c.id, StringComparer.Ordinal))
            {
                manifestIds.Add(c.id);
                string audioPath = $"{settings.AudioFolder}/{c.file}";
                var audio = AssetDatabase.LoadAssetAtPath<AudioClip>(audioPath);
                if (audio == null)
                    report.Errors.Add($"{c.id}: AudioClip not found at {audioPath}");
                else
                    CheckAudio(c, audio, report);

                ClipLabels.TryParse(c.label, out var label); // already validated
                var data = new ClipEntry.ImportData
                {
                    ClipId = c.id,
                    Label = label,
                    Zone = zonesById[c.position],
                    AudioClip = audio,
                    SubjectId = c.subject_id,
                    SourceRecordingId = c.source_recording_id,
                    Device = c.source.device,
                    SourceStartS = c.source.start_s,
                    SourceEndS = c.source.end_s,
                    DurationS = c.audio.duration_s,
                };

                var changed = new List<string>();
                var entry = GetOrCreate(existingClips, c.id, $"{settings.ClipsFolder}/{c.id}.asset",
                    e => e.ApplyImport(data, changed), out bool created);
                if (!created) Record(report.Changes, $"clip {c.id}", changed);
                if (created) report.ClipsCreated++;
                else if (changed.Count > 0) report.ClipsUpdated++;
                else report.ClipsUnchanged++;
                clips.Add(entry);
            }

            foreach (var pair in existingClips)
            {
                if (manifestIds.Contains(pair.Key)) continue;
                if (pair.Value.MarkStale())
                {
                    EditorUtility.SetDirty(pair.Value);
                    report.ClipsMarkedStale++;
                    report.Warnings.Add($"clip '{pair.Key}' is no longer in the manifest; marked stale (not deleted)");
                }
            }

            var library = AssetDatabase.LoadAssetAtPath<ClipLibrarySO>(settings.LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<ClipLibrarySO>();
                library.ApplyImport(zones, clips);
                AssetDatabase.CreateAsset(library, settings.LibraryPath);
            }
            else if (library.ApplyImport(zones, clips))
                EditorUtility.SetDirty(library);

            ReportOrphanAudio(manifest, settings.AudioFolder, report);
            ImportPools(settings, report);
            AssetDatabase.SaveAssets();
            return report;
        }

        // ---- loading and validation ----

        /// <summary>Creates a ClipPoolSO per study group. A missing split only warns: pools are needed for study sessions alone.</summary>
        static void ImportPools(ManifestImportSettings settings, ImportReport report)
        {
            string manifest = Path.GetFullPath(Path.Combine(ProjectRoot, settings.ManifestPath));
            string path = Path.Combine(Path.GetDirectoryName(manifest), SplitFile);
            if (!File.Exists(path))
            {
                report.Warnings.Add($"{SplitFile} not found, no clip pools imported. Run tools/build_split.py.");
                return;
            }

            StudySplit split;
            try
            {
                split = JsonUtility.FromJson<StudySplit>(File.ReadAllText(path));
            }
            catch (ArgumentException e)
            {
                report.Errors.Add($"{SplitFile}: {e.Message}");
                return;
            }
            var groups = new[]
            {
                ("training", split?.groups?.training),
                ("test_a", split?.groups?.test_a),
                ("test_b", split?.groups?.test_b),
            };
            var owner = new Dictionary<string, string>();
            foreach (var (id, group) in groups)
            {
                if (group?.subjects == null || group.subjects.Length == 0)
                {
                    report.Errors.Add($"{SplitFile}: group '{id}' is empty.");
                    return;
                }
                foreach (var subject in group.subjects)
                {
                    if (owner.TryGetValue(subject, out var other))
                    {
                        report.Errors.Add($"{SplitFile}: subject {subject} is in both {other} and {id}.");
                        return;
                    }
                    owner[subject] = id;
                }
            }

            string folder = Path.GetDirectoryName(settings.LibraryPath)?.Replace('\\', '/') + "/Pools";
            EnsureFolder(folder);
            foreach (var (id, group) in groups)
            {
                var subjects = new List<string>(group.subjects);
                var changed = new List<string>();
                string assetPath = $"{folder}/Pool_{id}.asset";
                var pool = AssetDatabase.LoadAssetAtPath<ClipPoolSO>(assetPath);
                if (pool == null)
                {
                    pool = ScriptableObject.CreateInstance<ClipPoolSO>();
                    pool.ApplyImport(id, subjects, changed);
                    AssetDatabase.CreateAsset(pool, assetPath);
                }
                else if (pool.ApplyImport(id, subjects, changed))
                {
                    EditorUtility.SetDirty(pool);
                    Record(report.Changes, $"pool {id}", changed);
                }
            }
        }

        static bool Load(ManifestImportSettings settings, ImportReport report, out ClipManifest manifest, out string clipsDir)
        {
            manifest = null;
            clipsDir = null;
            string path = Path.GetFullPath(Path.Combine(ProjectRoot, settings.ManifestPath));
            if (!File.Exists(path))
            {
                report.Errors.Add($"manifest not found at {path}. Run the Python pipeline first (README → Data preparation).");
                return false;
            }
            try
            {
                manifest = JsonUtility.FromJson<ClipManifest>(File.ReadAllText(path));
            }
            catch (ArgumentException e)
            {
                report.Errors.Add($"manifest is not valid JSON: {e.Message}");
                return false;
            }
            if (manifest != null && !string.IsNullOrEmpty(manifest.audio_root))
                clipsDir = Path.Combine(Path.GetDirectoryName(path) ?? "", manifest.audio_root);

            var result = ManifestValidator.Validate(manifest, clipsDir);
            report.Errors.AddRange(result.Errors);
            report.Warnings.AddRange(result.Warnings);
            return result.IsValid;
        }

        static void CheckAudio(ManifestClip c, AudioClip audio, ImportReport report)
        {
            if (audio.channels != 1)
                report.Errors.Add($"{c.id}: imported audio has {audio.channels} channels, expected 1");
            if (audio.frequency != c.audio.sample_rate)
                report.Errors.Add($"{c.id}: imported sample rate {audio.frequency} Hz, manifest says {c.audio.sample_rate} Hz");
            if (Mathf.Abs(audio.length - c.audio.duration_s) > DurationTolerance)
                report.Errors.Add($"{c.id}: imported duration {audio.length:F3} s, manifest says {c.audio.duration_s:F3} s");
        }

        // ---- audio ----

        static void CopyAudio(ClipManifest manifest, string clipsDir, string audioFolder, ImportReport report)
        {
            var toImport = new List<string>();
            foreach (var c in manifest.clips)
            {
                string src = Path.Combine(clipsDir, c.file);
                string assetPath = $"{audioFolder}/{c.file}";
                string dst = Path.Combine(ProjectRoot, assetPath);
                if (File.Exists(dst) && SameBytes(src, dst))
                {
                    report.AudioUnchanged++;
                }
                else
                {
                    File.Copy(src, dst, true);
                    report.AudioCopied++;
                }
                toImport.Add(assetPath);
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var assetPath in toImport)
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            foreach (var assetPath in toImport)
            {
                if (AssetImporter.GetAtPath(assetPath) is AudioImporter importer && ClipAudioSettings.Apply(importer))
                {
                    importer.SaveAndReimport();
                    report.AudioSettingsFixed++;
                }
            }
        }

        static void ReportOrphanAudio(ClipManifest manifest, string audioFolder, ImportReport report)
        {
            var expected = new HashSet<string>(manifest.clips.Select(c => c.file));
            string dir = Path.Combine(ProjectRoot, audioFolder);
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "*.wav"))
            {
                string name = Path.GetFileName(file);
                if (!expected.Contains(name))
                    report.Warnings.Add($"audio file '{name}' is not in the manifest; left in place");
            }
        }

        static bool SameBytes(string a, string b)
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
        }

        // ---- assets ----

        static Dictionary<string, T> Index<T>(string folder, Func<T, string> key, ImportReport report) where T : ScriptableObject
        {
            var result = new Dictionary<string, T>();
            if (!AssetDatabase.IsValidFolder(folder)) return result;
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null) continue;
                string id = key(asset);
                if (string.IsNullOrEmpty(id))
                    report.Warnings.Add($"{path} has no id; ignored");
                else if (result.TryGetValue(id, out var other))
                    report.Errors.Add($"two {typeof(T).Name} assets share id '{id}': {AssetDatabase.GetAssetPath(other)} and {path}. Remove one and import again.");
                else
                    result[id] = asset;
            }
            return result;
        }

        /// <summary>
        /// Applies <paramref name="apply"/> to the existing asset, or to a new instance that is then
        /// saved. New assets are filled before CreateAsset: an asset written empty and filled later
        /// can be reloaded from the empty file by a reimport before SaveAssets runs.
        /// </summary>
        static T GetOrCreate<T>(Dictionary<string, T> existing, string id, string newPath, Func<T, bool> apply, out bool created)
            where T : ScriptableObject
        {
            if (existing.TryGetValue(id, out var asset))
            {
                created = false;
                if (apply(asset))
                    EditorUtility.SetDirty(asset);
                return asset;
            }
            asset = ScriptableObject.CreateInstance<T>();
            asset.name = Path.GetFileNameWithoutExtension(newPath);
            apply(asset);
            AssetDatabase.CreateAsset(asset, newPath);
            created = true;
            return asset;
        }

        static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        static ManifestImportSettings LoadOrCreateSettings()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(ManifestImportSettings));
            if (guids.Length > 1)
                Debug.LogWarning($"ManifestImporter: {guids.Length} ManifestImportSettings assets found; using the first.");
            if (guids.Length > 0)
                return AssetDatabase.LoadAssetAtPath<ManifestImportSettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
            var settings = ScriptableObject.CreateInstance<ManifestImportSettings>();
            AssetDatabase.CreateAsset(settings, ManifestImportSettings.DefaultAssetPath);
            Debug.Log($"ManifestImporter: created {ManifestImportSettings.DefaultAssetPath} with default paths.");
            return settings;
        }

        // ---- reporting ----

        static void Record(List<string> changes, string what, List<string> fields)
        {
            if (fields.Count > 0)
                changes.Add($"{what}: {string.Join(", ", fields)}");
        }

        static void Log(ImportReport report)
        {
            string text = "ManifestImporter: " + report.Summary();
            if (report.Errors.Count > 0) Debug.LogError(text);
            else if (report.Warnings.Count > 0) Debug.LogWarning(text);
            else Debug.Log(text);
        }

        static string Truncate(string text)
        {
            const int max = 1500;
            return text.Length <= max ? text : text.Substring(0, max) + "\n… (full report in the Console)";
        }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    }
}

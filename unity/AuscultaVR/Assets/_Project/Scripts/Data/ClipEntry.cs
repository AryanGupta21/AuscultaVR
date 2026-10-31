using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Data
{
    /// <summary>
    /// One processed lung-sound clip. Created and updated by the ManifestImporter; the
    /// "From manifest" fields are owned by the importer, the "Authored" fields by people.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Clip Entry", fileName = "Clip")]
    public sealed class ClipEntry : ScriptableObject
    {
        [Header("From manifest")]
        [SerializeField, ImporterOwned] string clipId;
        [SerializeField, ImporterOwned] ClipLabel label;
        [SerializeField, ImporterOwned] AuscultationZoneSO zone;
        [SerializeField, ImporterOwned] AudioClip audioClip;
        [SerializeField, ImporterOwned] string subjectId;
        [SerializeField, ImporterOwned] string sourceRecordingId;
        [SerializeField, ImporterOwned] string device;
        [SerializeField, ImporterOwned] float sourceStartS;
        [SerializeField, ImporterOwned] float sourceEndS;
        [SerializeField, ImporterOwned] float durationS;
        [Tooltip("Set by the importer when the clip is no longer in the manifest.")]
        [SerializeField, ImporterOwned] bool stale;

        [Header("Authored")]
        [Tooltip("Keep this clip out of sessions, e.g. after a listening check.")]
        [SerializeField] bool excluded;
        [SerializeField] string exclusionReason;
        [SerializeField, TextArea] string notes;

        public string ClipId => clipId;
        public ClipLabel Label => label;
        public AuscultationZoneSO Zone => zone;
        public string PositionId => zone != null ? zone.PositionId : null;
        public AudioClip AudioClip => audioClip;
        public string SubjectId => subjectId;
        public string SourceRecordingId => sourceRecordingId;
        public string Device => device;
        public float SourceStartS => sourceStartS;
        public float SourceEndS => sourceEndS;
        public float DurationS => durationS;
        public bool IsStale => stale;
        public bool IsExcluded => excluded;
        public string ExclusionReason => exclusionReason;
        public string Notes => notes;

        /// <summary>True when the clip has an id, audio and zone. Allocation-free.</summary>
        public bool HasRequiredReferences => !string.IsNullOrEmpty(clipId) && audioClip != null && zone != null;

        /// <summary>True when the clip may be used in a session.</summary>
        public bool IsUsable => HasRequiredReferences && !stale && !excluded;

        /// <summary>Lists what is wrong with this entry; empty when valid.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (string.IsNullOrEmpty(clipId)) problems.Add("missing clip id");
            if (audioClip == null) problems.Add("missing AudioClip");
            if (zone == null) problems.Add("missing zone");
            else if (string.IsNullOrEmpty(zone.PositionId)) problems.Add("zone has no position id");
            if (durationS <= 0f) problems.Add("duration is not positive");
            return problems;
        }

        internal struct ImportData
        {
            public string ClipId;
            public ClipLabel Label;
            public AuscultationZoneSO Zone;
            public AudioClip AudioClip;
            public string SubjectId;
            public string SourceRecordingId;
            public string Device;
            public float SourceStartS;
            public float SourceEndS;
            public float DurationS;
        }

        /// <summary>Writes the manifest-owned fields and clears <see cref="IsStale"/>. Authored fields are untouched.</summary>
        internal bool ApplyImport(ImportData d, List<string> changed)
        {
            int before = changed.Count;
            ImportField.Set(ref clipId, d.ClipId, nameof(clipId), changed);
            ImportField.Set(ref label, d.Label, nameof(label), changed);
            ImportField.Set(ref zone, d.Zone, nameof(zone), changed);
            ImportField.Set(ref audioClip, d.AudioClip, nameof(audioClip), changed);
            ImportField.Set(ref subjectId, d.SubjectId, nameof(subjectId), changed);
            ImportField.Set(ref sourceRecordingId, d.SourceRecordingId, nameof(sourceRecordingId), changed);
            ImportField.Set(ref device, d.Device, nameof(device), changed);
            ImportField.Set(ref sourceStartS, d.SourceStartS, nameof(sourceStartS), changed);
            ImportField.Set(ref sourceEndS, d.SourceEndS, nameof(sourceEndS), changed);
            ImportField.Set(ref durationS, d.DurationS, nameof(durationS), changed);
            ImportField.Set(ref stale, false, nameof(stale), changed);
            return changed.Count > before;
        }

        internal bool MarkStale()
        {
            if (stale) return false;
            stale = true;
            return true;
        }

        internal void SetAuthoredForTests(bool isExcluded, string reason, string text)
        {
            excluded = isExcluded;
            exclusionReason = reason;
            notes = text;
        }
    }
}

using UnityEngine;

namespace AuscultaVR.Data
{
    /// <summary>
    /// One anatomical auscultation position. Identity comes from the manifest; description and
    /// volume trim are authored. Clips are not listed here: each <see cref="ClipEntry"/> points to
    /// its zone and <see cref="ClipLibrarySO.ClipsFor"/> answers the reverse question.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Auscultation Zone", fileName = "Zone")]
    public sealed class AuscultationZoneSO : ScriptableObject
    {
        [Header("From manifest")]
        [SerializeField, ImporterOwned] string positionId;
        [SerializeField, ImporterOwned] string displayName;
        [SerializeField, ImporterOwned] string icbhiCode;

        [Header("Authored")]
        [SerializeField, TextArea] string description;
        [Tooltip("Multiplies the session volume for clips played at this zone.")]
        [SerializeField, Range(0f, 2f)] float volumeTrim = 1f;

        /// <summary>Stable id, e.g. "anterior-left".</summary>
        public string PositionId => positionId;
        public string DisplayName => displayName;
        public string IcbhiCode => icbhiCode;
        public string Description => description;
        public float VolumeTrim => volumeTrim;

        /// <summary>Writes the manifest-owned fields. Returns the names of fields that changed.</summary>
        internal bool ApplyImport(string id, string name, string code, System.Collections.Generic.List<string> changed)
        {
            int before = changed.Count;
            ImportField.Set(ref positionId, id, nameof(positionId), changed);
            ImportField.Set(ref displayName, name, nameof(displayName), changed);
            ImportField.Set(ref icbhiCode, code, nameof(icbhiCode), changed);
            return changed.Count > before;
        }

        internal void SetAuthoredForTests(string text, float trim)
        {
            description = text;
            volumeTrim = trim;
        }
    }
}
